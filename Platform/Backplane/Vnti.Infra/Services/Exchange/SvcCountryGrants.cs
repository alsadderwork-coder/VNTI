using System.Text.Json;
using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Messaging;
using Vnti.Infra.NHibernate;
using Vnti.Infra.Services.Audit;
using Vnti.Infra.Services.Identity;

namespace Vnti.Infra.Services.Exchange;

/// <summary>What this country currently grants one other member.</summary>
public sealed record GrantInForce(string ClientId, string MemberCountry, IntegrationClientStatus Status, IReadOnlyList<string> Permissions, IReadOnlyList<string> Networks);

/// <summary>
/// The grants of this country as each of its deployments sees them (ADR-047): the node reads its own integration clients,
/// the traveller service reads the copy its node sent. Read on every message from another country, so a suspension or a
/// narrower grant applies at once.
/// </summary>
public sealed class SvcCountryGrants(UnitOfWork unitOfWork, SvcAudit audit, StoreKind store)
{
    public async Task<GrantInForce?> FindAsync(string memberCountry, CancellationToken cancellationToken)
    {
        if (store == StoreKind.Node)
        {
            var client = await unitOfWork.Session.Query<IntegrationClient>().SingleOrDefaultAsync(c => c.MemberCountry == memberCountry, cancellationToken);
            return client is null ? null : new GrantInForce(client.ClientId, memberCountry, client.Status, AccessResolver.Parse(client.ScopesJson), AccessResolver.Parse(client.NetworksJson));
        }

        var copy = await unitOfWork.Session.GetAsync<CountryGrant>(memberCountry, cancellationToken);
        return copy is null ? null : new GrantInForce(copy.ClientId, memberCountry, copy.Status, AccessResolver.Parse(copy.PermissionsJson), AccessResolver.Parse(copy.NetworksJson));
    }

    /// <summary>Traveller service: keeps the node's message as the grant in force, unless a newer one is already here.</summary>
    public async Task MirrorAsync(CountryGrantChangedV1 change, CancellationToken cancellationToken)
    {
        var copy = await unitOfWork.Session.GetAsync<CountryGrant>(change.MemberCountry, cancellationToken);
        var known = copy is not null;
        copy ??= CountryGrant.Create(change.MemberCountry);
        if (known && copy.Revision >= change.Revision)
        {
            return;
        }

        copy.ClientId = change.ClientId;
        copy.Status = Enum.Parse<IntegrationClientStatus>(change.Status);
        copy.PermissionsJson = JsonSerializer.Serialize(change.Permissions);
        copy.NetworksJson = JsonSerializer.Serialize(change.Networks);
        copy.Revision = change.Revision;
        copy.UpdatedAt = change.ChangedAt;
        if (!known)
        {
            await unitOfWork.Session.SaveAsync(copy, cancellationToken);
        }

        await audit.AppendAsync(unitOfWork.Session, new AuditEntry("federation", "country-grant.received", AuditOutcomes.Succeeded, TargetType: nameof(CountryGrant), TargetId: $"{change.MemberCountry} {change.ClientId}",
            Reason: $"{change.Status}; permissions {string.Join(", ", change.Permissions)}; networks {string.Join(", ", change.Networks)}"), cancellationToken);
    }
}
