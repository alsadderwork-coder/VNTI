using System.Text.Json;
using System.Text.RegularExpressions;
using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Core.Services.Messaging;
using Vnti.Infra.Messaging;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Assessments;
using Vnti.Infra.Services.Audit;
using Vnti.Infra.Services.Catalogue;
using Vnti.Infra.Services.Integrations;
using Vnti.Infra.Services.Movement;
using Vnti.Infra.Services.Payments;
using Vnti.Infra.Services.Reporting;
using Vnti.Infra.Services.Scheduling;
using Vnti.Infra.Services.Trips;
using Vnti.Infra.Services.Wallet;
using Vnti.Infra.Settings;

namespace Vnti.Infra.Services.Exchange;

public sealed record CrossBorderRequestInput(string SourceCountry, string Purpose, string LegalBasis, IReadOnlyList<string> Scope);

public sealed record CrossBorderDecisionInput(bool Release, IReadOnlyList<string>? Scope, string Note);

/// <summary>Released data as it appears in the source country's signed answer.</summary>
public sealed record ReleasedApplication(string ApplicationNumber, string ProductCode, string Status, DateTimeOffset ReceivedAt, DateTimeOffset? DecidedAt);

public sealed record ReleasedDecision(string ApplicationNumber, string Outcome, string ReasonCode, string Stage, DateTimeOffset DecidedAt);

public sealed record ReleasedAuthorisation(string AuthorisationNumber, string ProductCode, string Status, DateTimeOffset ValidFrom, DateTimeOffset ValidUntil);

public sealed record ReleasedData(
    IReadOnlyList<ReleasedApplication>? Applications,
    IReadOnlyList<ReleasedDecision>? Decisions,
    IReadOnlyList<ReleasedAuthorisation>? Authorisations,
    MovementComplianceSummary? Movement = null);

/// <summary>The body the source node signs. Binds the answer to the request, both countries and the purpose.</summary>
public sealed record AttestationBody(
    Guid RequestId,
    string SourceCountry,
    string RequesterCountry,
    string Purpose,
    string LegalBasis,
    string Outcome,
    IReadOnlyList<string> ReleasedScope,
    ReleasedData? Data,
    string? Note,
    DateTimeOffset DecidedAt);

public sealed record CrossBorderView(
    Guid Id,
    Guid RequestId,
    CrossBorderDirection Direction,
    string CounterpartCountry,
    string ApplicationNumber,
    string Purpose,
    string LegalBasis,
    IReadOnlyList<string> Scope,
    string RequestedBy,
    DateTimeOffset RequestedAt,
    CrossBorderStatus Status,
    IReadOnlyList<string> ReleasedScope,
    string? DecidedBy,
    string? DecisionNote,
    DateTimeOffset? DecidedAt,
    ReleasedData? Data,
    IReadOnlyDictionary<string, int>? AvailableRecords);

/// <summary>
/// Cross-country data requests (FR-FED-003..007). The requesting node asks through the home, which maps
/// subject ids; the source country's supervisor decides under its own law and returns only the scopes
/// it allows, in an attestation signed by the source node. Both sides keep the request and audit it.
/// </summary>
public sealed partial class SvcCrossBorder(
    UnitOfWork unitOfWork,
    SvcAudit audit,
    NodeSettings settings,
    ISourceAttestations attestations,
    SvcMovement movements,
    TimeProvider timeProvider)
{
    public const string AuditPurpose = MessagePurposes.CrossBorderDataRequest;
    private const int MaxText = 500;

    public async Task<CrossBorderView> RequestAsync(Guid applicationId, CrossBorderRequestInput input, string actor, CancellationToken cancellationToken)
    {
        var source = (input.SourceCountry ?? string.Empty).Trim().ToUpperInvariant();
        if (!CountryPattern().IsMatch(source))
        {
            throw ServiceProblemException.Invalid("sourceCountry", "give the two-letter code of a participating country");
        }

        if (source == settings.CountryValue)
        {
            throw ServiceProblemException.Invalid("sourceCountry", "a country cannot ask itself");
        }

        var purpose = RequireText(input.Purpose, "purpose");
        var legalBasis = RequireText(input.LegalBasis, "legalBasis");
        var scope = ValidateScope(input.Scope, DataAccessScopes.All);

        var session = unitOfWork.Session;
        var application = await session.GetAsync<DestinationApplication>(applicationId, cancellationToken) ?? throw ServiceProblemException.NotFound("application");
        if (string.IsNullOrEmpty(application.HomeDeployment))
        {
            throw ServiceProblemException.Conflict("no-home", "this application has no known home service to carry the request");
        }

        var open = await session.Query<CrossBorderRequest>().AnyAsync(
            r => r.ApplicationId == applicationId && r.CounterpartCountry == source && r.Status == CrossBorderStatus.Pending,
            cancellationToken);
        if (open)
        {
            throw ServiceProblemException.Conflict("pending", "a request to this country for this application is still pending");
        }

        var now = timeProvider.GetUtcNow();
        var requestId = Guid.CreateVersion7();
        var row = CrossBorderRequest.Create(
            Guid.CreateVersion7(), settings.CountryValue, requestId, CrossBorderDirection.Outgoing, source, application.Id,
            application.ApplicationNumber, application.SubjectId, purpose, legalBasis, scope, actor, now, now);
        row.RelayDeployment = application.HomeDeployment;
        await session.SaveAsync(row, cancellationToken);
        await session.EnqueueAsync(
            application.HomeDeployment,
            MessageTypes.DataAccessRequest,
            MessagePurposes.CrossBorderDataRequest,
            requestId.ToString(),
            new DataAccessRequestV1(requestId, application.SubjectId, source, application.ApplicationNumber, purpose, legalBasis, scope, actor, now),
            now,
            cancellationToken);
        await audit.AppendAsync(session, new AuditEntry(
            actor, "cross-border.requested", AuditOutcomes.Succeeded, settings.CountryValue,
            TargetType: "application", TargetId: application.Id.ToString(),
            Reason: Describe(source, legalBasis, scope), Purpose: purpose, CorrelationId: requestId.ToString()), cancellationToken);
        return ToView(row, null, null);
    }

    public async Task<IReadOnlyList<CrossBorderView>> ForApplicationAsync(Guid applicationId, CancellationToken cancellationToken)
    {
        var rows = await unitOfWork.Session.Query<CrossBorderRequest>()
            .Where(r => r.ApplicationId == applicationId && r.Direction == CrossBorderDirection.Outgoing)
            .OrderByDescending(r => r.RequestedAt)
            .ToListAsync(cancellationToken);
        var views = new List<CrossBorderView>(rows.Count);
        foreach (var row in rows)
        {
            views.Add(ToView(row, await ReadReleasedAsync(row), null));
        }

        return views;
    }

    /// <summary>Home to source node: records another country's request for this country's supervisor.</summary>
    public async Task ReceiveAsync(DataAccessForwardV1 request, string relay, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var exists = await session.Query<CrossBorderRequest>().AnyAsync(r => r.RequestId == request.RequestId && r.Direction == CrossBorderDirection.Incoming, cancellationToken);
        if (exists)
        {
            return;
        }

        var now = timeProvider.GetUtcNow();
        var scope = request.Scope.Where(DataAccessScopes.All.Contains).Distinct().ToList();
        var row = CrossBorderRequest.Create(
            Guid.CreateVersion7(), settings.CountryValue, request.RequestId, CrossBorderDirection.Incoming, request.RequesterCountry, null,
            Truncate(request.ApplicationNumber, 100), request.SubjectId, Truncate(request.Purpose, MaxText), Truncate(request.LegalBasis, MaxText),
            scope, Truncate(request.RequestedBy, 200), request.RequestedAt, now);
        row.RelayDeployment = relay;
        await session.SaveAsync(row, cancellationToken);
        await audit.AppendAsync(session, new AuditEntry(
            $"node:{request.RequesterCountry}", "cross-border.received", AuditOutcomes.Succeeded, settings.CountryValue,
            TargetType: "subject", TargetId: request.SubjectId,
            Reason: Describe(request.RequesterCountry, request.LegalBasis, scope), Purpose: Truncate(request.Purpose, MaxText),
            CorrelationId: request.RequestId.ToString()), cancellationToken);

        if (scope.Count == 0)
        {
            // Nothing the protocol allows was asked for: refuse at once rather than queue it.
            await RespondAsync(row, released: false, [], "No requested scope is one this country can release.", "system", cancellationToken);
        }
    }

    public async Task<IReadOnlyList<CrossBorderView>> IncomingAsync(bool openOnly, string actor, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var query = session.Query<CrossBorderRequest>().Where(r => r.Direction == CrossBorderDirection.Incoming);
        if (openOnly)
        {
            query = query.Where(r => r.Status == CrossBorderStatus.Pending);
        }

        var rows = await query.OrderBy(r => r.RequestedAt).Take(100).ToListAsync(cancellationToken);
        var views = new List<CrossBorderView>(rows.Count);
        foreach (var row in rows)
        {
            var available = row.Status == CrossBorderStatus.Pending ? await CountAvailableAsync(row.SubjectId, cancellationToken) : null;
            views.Add(ToView(row, null, available));
        }

        await audit.AppendAsync(session, new AuditEntry(actor, "cross-border.incoming-listed", AuditOutcomes.Succeeded, settings.CountryValue, Purpose: AuditPurpose), cancellationToken);
        return views;
    }

    public async Task<CrossBorderView> DecideAsync(Guid id, CrossBorderDecisionInput input, string actor, CancellationToken cancellationToken)
    {
        var note = RequireText(input.Note, "note");
        var session = unitOfWork.Session;
        var row = await session.GetAsync<CrossBorderRequest>(id, global::NHibernate.LockMode.Upgrade, cancellationToken);
        if (row is null || row.Direction != CrossBorderDirection.Incoming)
        {
            throw ServiceProblemException.NotFound("request");
        }

        if (row.Status != CrossBorderStatus.Pending)
        {
            throw ServiceProblemException.Conflict("decided", "this request is already decided");
        }

        var scope = input.Release ? ValidateScope(input.Scope, Split(row.Scope)) : [];
        await RespondAsync(row, input.Release, scope, note, actor, cancellationToken);
        return ToView(row, null, null);
    }

    /// <summary>Home service to requesting node: the source country's answer, or the home's notice that it could not route.</summary>
    public async Task ReceiveResponseAsync(DataAccessResponseV1 response, string relay, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var row = await session.Query<CrossBorderRequest>()
            .SingleOrDefaultAsync(r => r.RequestId == response.RequestId && r.Direction == CrossBorderDirection.Outgoing, cancellationToken);
        if (row is null || row.Status != CrossBorderStatus.Pending || row.RelayDeployment != relay)
        {
            return;
        }

        row.DecidedAt = response.RespondedAt;
        if (response.Outcome == DataAccessOutcomes.Undeliverable)
        {
            row.Status = CrossBorderStatus.Undeliverable;
            row.DecisionNote = Truncate(response.Note ?? "The request could not be delivered.", MaxText);
        }
        else
        {
            var body = await VerifyAsync(row, response.Attestation);
            if (body is null || body.Outcome != response.Outcome)
            {
                row.Status = CrossBorderStatus.InvalidResponse;
                row.DecisionNote = "The answer's signature or content did not verify; nothing from it is used.";
            }
            else
            {
                row.Status = body.Outcome == DataAccessOutcomes.Released ? CrossBorderStatus.Released : CrossBorderStatus.Refused;
                row.ReleasedScope = string.Join(',', body.ReleasedScope);
                row.DecisionNote = body.Note is null ? null : Truncate(body.Note, MaxText);
                row.Attestation = response.Attestation;
            }
        }

        await audit.AppendAsync(session, new AuditEntry(
            $"node:{row.CounterpartCountry}", "cross-border.answered",
            row.Status == CrossBorderStatus.InvalidResponse ? AuditOutcomes.Failed : AuditOutcomes.Succeeded, settings.CountryValue,
            TargetType: "application", TargetId: row.ApplicationId?.ToString(),
            Reason: $"{row.Status}; released [{row.ReleasedScope}]", Purpose: row.Purpose, CorrelationId: row.RequestId.ToString()), cancellationToken);
    }

    private async Task RespondAsync(CrossBorderRequest row, bool released, IReadOnlyList<string> scope, string note, string actor, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var now = timeProvider.GetUtcNow();
        var outcome = released ? DataAccessOutcomes.Released : DataAccessOutcomes.Refused;
        var data = released ? await CollectAsync(row.SubjectId, scope, cancellationToken) : null;
        var body = new AttestationBody(row.RequestId, settings.CountryValue, row.CounterpartCountry, row.Purpose, row.LegalBasis, outcome, scope, data, note, now);
        var attestation = attestations.Sign(Deployments.Node(row.CounterpartCountry), row.RequestId, JsonSerializer.SerializeToElement(body, Outbox.JsonOptions));

        row.Status = released ? CrossBorderStatus.Released : CrossBorderStatus.Refused;
        row.ReleasedScope = string.Join(',', scope);
        row.DecidedBy = actor;
        row.DecisionNote = note;
        row.DecidedAt = now;
        row.Attestation = attestation;

        await session.EnqueueAsync(
            row.RelayDeployment,
            MessageTypes.DataAccessResponse,
            MessagePurposes.CrossBorderDataRequest,
            row.RequestId.ToString(),
            new DataAccessResponseV1(row.RequestId, outcome, attestation, null, now),
            now,
            cancellationToken);
        await audit.AppendAsync(session, new AuditEntry(
            actor, released ? "cross-border.released" : "cross-border.refused", AuditOutcomes.Succeeded, settings.CountryValue,
            TargetType: "subject", TargetId: row.SubjectId,
            Reason: $"to {row.CounterpartCountry}; released [{row.ReleasedScope}]; {note}", Purpose: row.Purpose, CorrelationId: row.RequestId.ToString()), cancellationToken);
    }

    private async Task<ReleasedData> CollectAsync(string subjectId, IReadOnlyList<string> scope, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var applications = await session.Query<DestinationApplication>().Where(a => a.SubjectId == subjectId).OrderBy(a => a.ReceivedAt).ToListAsync(cancellationToken);

        List<ReleasedDecision>? decisions = null;
        if (scope.Contains(DataAccessScopes.DecisionHistory))
        {
            var ids = applications.Select(a => a.Id).ToList();
            var numbers = applications.ToDictionary(a => a.Id, a => a.ApplicationNumber);
            var rows = await session.Query<Decision>().Where(d => ids.Contains(d.ApplicationId)).OrderBy(d => d.DecidedAt).ToListAsync(cancellationToken);
            decisions = rows.Select(d => new ReleasedDecision(numbers[d.ApplicationId], d.Outcome.ToString(), d.ReasonCode, d.Stage.ToString(), d.DecidedAt)).ToList();
        }

        List<ReleasedAuthorisation>? authorisations = null;
        if (scope.Contains(DataAccessScopes.AuthorisationStatus))
        {
            var rows = await session.Query<Authorisation>().Where(a => a.SubjectId == subjectId).OrderBy(a => a.ValidFrom).ToListAsync(cancellationToken);
            authorisations = rows.Select(a => new ReleasedAuthorisation(a.AuthorisationNumber, a.ProductCode, a.Status.ToString(), a.ValidFrom, a.ValidUntil)).ToList();
        }

        var released = scope.Contains(DataAccessScopes.ApplicationHistory)
            ? applications.Select(a => new ReleasedApplication(a.ApplicationNumber, a.ProductCode, a.Status.ToString(), a.ReceivedAt, a.DecidedAt)).ToList()
            : null;
        var movement = scope.Contains(DataAccessScopes.MovementCompliance) ? await movements.SummaryAsync(subjectId, cancellationToken) : null;
        return new ReleasedData(released, decisions, authorisations, movement);
    }

    private async Task<IReadOnlyDictionary<string, int>> CountAvailableAsync(string subjectId, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var ids = await session.Query<DestinationApplication>().Where(a => a.SubjectId == subjectId).Select(a => a.Id).ToListAsync(cancellationToken);
        var decisions = ids.Count == 0 ? 0 : await session.Query<Decision>().CountAsync(d => ids.Contains(d.ApplicationId), cancellationToken);
        var authorisations = await session.Query<Authorisation>().CountAsync(a => a.SubjectId == subjectId, cancellationToken);
        return new Dictionary<string, int>
        {
            [DataAccessScopes.ApplicationHistory] = ids.Count,
            [DataAccessScopes.DecisionHistory] = decisions,
            [DataAccessScopes.AuthorisationStatus] = authorisations,
            [DataAccessScopes.MovementCompliance] = authorisations,
        };
    }

    private async Task<AttestationBody?> VerifyAsync(CrossBorderRequest row, string? attestation)
    {
        if (string.IsNullOrEmpty(attestation))
        {
            return null;
        }

        var check = await attestations.VerifyAsync(attestation, Deployments.Node(row.CounterpartCountry), row.RequestId);
        if (!check.IsValid || check.Body is not { } element)
        {
            return null;
        }

        var body = element.Deserialize<AttestationBody>(Outbox.JsonOptions);
        return body is not null
            && body.RequestId == row.RequestId
            && body.SourceCountry == row.CounterpartCountry
            && body.RequesterCountry == settings.CountryValue
            && body.ReleasedScope.All(Split(row.Scope).Contains)
            ? body
            : null;
    }

    /// <summary>Released data is shown only from an attestation that still verifies.</summary>
    private async Task<ReleasedData?> ReadReleasedAsync(CrossBorderRequest row) =>
        row.Status == CrossBorderStatus.Released ? (await VerifyAsync(row, row.Attestation))?.Data : null;

    private static CrossBorderView ToView(CrossBorderRequest r, ReleasedData? data, IReadOnlyDictionary<string, int>? available) => new(
        r.Id, r.RequestId, r.Direction, r.CounterpartCountry, r.ApplicationNumber, r.Purpose, r.LegalBasis, Split(r.Scope), r.RequestedBy,
        r.RequestedAt, r.Status, Split(r.ReleasedScope), r.DecidedBy, r.DecisionNote, r.DecidedAt, data, available);

    private static List<string> ValidateScope(IReadOnlyList<string>? scope, IReadOnlyList<string> allowed)
    {
        var list = (scope ?? []).Select(s => s.Trim()).Distinct().ToList();
        if (list.Count == 0 || list.Any(s => !allowed.Contains(s)))
        {
            throw ServiceProblemException.Invalid("scope", $"choose one or more of: {string.Join(", ", allowed)}");
        }

        return list;
    }

    private static string RequireText(string? value, string field)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text) || text.Length > MaxText)
        {
            throw ServiceProblemException.Invalid(field, $"{field} is required (at most {MaxText} characters)");
        }

        return text;
    }

    private static string Describe(string counterpart, string legalBasis, IEnumerable<string> scope) =>
        $"{counterpart}; basis: {legalBasis}; scope [{string.Join(',', scope)}]";

    private static string Truncate(string text, int max) => text.Length <= max ? text : text[..max];

    private static string[] Split(string? value) => string.IsNullOrEmpty(value) ? [] : value.Split(',');

    [GeneratedRegex("^[A-Z]{2}$")]
    private static partial Regex CountryPattern();
}
