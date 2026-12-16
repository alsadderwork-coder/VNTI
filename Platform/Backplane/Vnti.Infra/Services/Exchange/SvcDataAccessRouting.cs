using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Services.Messaging;
using Vnti.Infra.EventHandlers;
using Vnti.Infra.Integration;
using Vnti.Infra.Messaging;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Attachments;
using Vnti.Infra.Services.Audit;
using Vnti.Infra.Services.Catalogue;
using Vnti.Infra.Services.Identity;
using Vnti.Infra.Services.Notifications;
using Vnti.Infra.Services.Travellers;
using Vnti.Infra.Services.Trust;
using Vnti.Infra.Services.Wallet;
using Vnti.Infra.Settings;

namespace Vnti.Infra.Services.Exchange;

/// <summary>
/// Routes cross-country data requests between nodes (FR-FED-003..006). The home maps the requester's
/// subject id to the source country's, forwards the request, and relays the source's signed answer.
/// It records who asked whom, why and the outcome; it does not keep or decide on the released data.
/// </summary>
public sealed class SvcDataAccessRouting(
    UnitOfWork vault,
    SvcAudit vaultAudit,
    SvcCatalogue catalogue,
    TimeProvider timeProvider)
{
    public async Task RouteRequestAsync(string sender, DataAccessRequestV1 request, CancellationToken cancellationToken)
    {
        var session = vault.Session;
        var requester = Deployments.CountryOf(sender)!;
        var source = request.SourceCountry.ToUpperInvariant();
        var now = timeProvider.GetUtcNow();

        if (await session.GetAsync<DataAccessRoute>(request.RequestId, cancellationToken) is not null)
        {
            return;
        }

        var participating = (await catalogue.ListCurrentAsync(cancellationToken)).Select(c => c.Destination).ToHashSet(StringComparer.Ordinal);
        string? problem = source == requester || !participating.Contains(source) ? $"{source} is not a participating country" : null;
        var mapping = problem is null ? await SubjectMappings.FindAsync(session, requester, request.SubjectId, cancellationToken) : null;
        if (problem is null && mapping is null)
        {
            problem = "the subject is not known to the platform";
        }

        if (problem is not null || mapping is null)
        {
            await session.EnqueueAsync(sender, MessageTypes.DataAccessResponse, MessagePurposes.CrossBorderDataRequest, request.RequestId.ToString(),
                new DataAccessResponseV1(request.RequestId, DataAccessOutcomes.Undeliverable, null, $"Not delivered: {problem}.", now), now, cancellationToken);
            await vaultAudit.AppendAsync(session, new AuditEntry(sender, "cross-border.undeliverable", AuditOutcomes.Denied, Reason: problem, Purpose: request.Purpose, CorrelationId: request.RequestId.ToString()), cancellationToken);
            return;
        }

        // The source country may never have seen this traveller: it still decides, and answers with no records.
        var target = await SubjectMappings.GetOrCreateAsync(session, mapping.TravellerId, source, cancellationToken);
        await session.SaveAsync(DataAccessRoute.Create(request.RequestId, mapping.TravellerId, requester, source, request.Purpose, request.LegalBasis, request.Scope, request.RequestedBy, now), cancellationToken);
        await session.EnqueueAsync(Deployments.Node(source), MessageTypes.DataAccessForward, MessagePurposes.CrossBorderDataRequest, request.RequestId.ToString(),
            new DataAccessForwardV1(request.RequestId, requester, target.SubjectId, request.ApplicationNumber, request.Purpose, request.LegalBasis, request.Scope, request.RequestedBy, request.RequestedAt),
            now, cancellationToken);
        await vaultAudit.AppendAsync(session, new AuditEntry(
            sender, "cross-border.routed", AuditOutcomes.Succeeded,
            TargetType: "traveller", TargetId: mapping.TravellerId.ToString(),
            Reason: $"{requester} to {source}; basis: {request.LegalBasis}; scope [{string.Join(',', request.Scope)}]",
            Purpose: request.Purpose, CorrelationId: request.RequestId.ToString()), cancellationToken);
    }

    public async Task RouteResponseAsync(string sender, DataAccessResponseV1 response, CancellationToken cancellationToken)
    {
        var session = vault.Session;
        var route = await session.GetAsync<DataAccessRoute>(response.RequestId, global::NHibernate.LockMode.Upgrade, cancellationToken);
        if (route is null || sender != Deployments.Node(route.SourceCountry))
        {
            await vaultAudit.AppendAsync(session, new AuditEntry(sender, "cross-border.answer-rejected", AuditOutcomes.Denied, Reason: "no matching request from this source", CorrelationId: response.RequestId.ToString()), cancellationToken);
            return;
        }

        if (route.Outcome is not null || response.Outcome == DataAccessOutcomes.Undeliverable)
        {
            return;
        }

        var now = timeProvider.GetUtcNow();
        route.Outcome = response.Outcome;
        route.RespondedAt = now;
        await session.EnqueueAsync(Deployments.Node(route.RequesterCountry), MessageTypes.DataAccessResponse, MessagePurposes.CrossBorderDataRequest, response.RequestId.ToString(),
            response, now, cancellationToken);
        await vaultAudit.AppendAsync(session, new AuditEntry(
            sender, "cross-border.answer-relayed", AuditOutcomes.Succeeded,
            TargetType: "traveller", TargetId: route.TravellerId.ToString(),
            Reason: $"{response.Outcome} from {route.SourceCountry} to {route.RequesterCountry}", Purpose: route.Purpose, CorrelationId: response.RequestId.ToString()), cancellationToken);
    }
}
