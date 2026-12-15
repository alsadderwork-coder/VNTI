using System.Text.Json;
using NHibernate.Linq;
using Vnti.Core.Domain.Catalogue;
using Vnti.Core.Domain.Travellers;
using Vnti.Core.Services.Messaging;
using Vnti.Infra.Messaging;
using Vnti.Infra.Persistence;

namespace Vnti.Infra.Services.Hub;

public sealed record CatalogueItem(string Destination, string ProductCode, int Version, string Name, ProductPublication Publication, DateTimeOffset PublishedAt);

/// <summary>Hub catalogue mirror (FR-CAT): read-only copies of what each node published. The node stays the authority.</summary>
public sealed class SvcCatalogue(UnitOfWork hub)
{
    public async Task<IReadOnlyList<CatalogueItem>> ListCurrentAsync(CancellationToken cancellationToken) =>
        (await hub.Session.Query<CatalogueEntry>().Where(e => e.Current).OrderBy(e => e.Destination).ThenBy(e => e.ProductCode).ToListAsync(cancellationToken))
        .Select(ToItem).ToList();

    public async Task<CatalogueItem?> FindCurrentAsync(string destination, string productCode, CancellationToken cancellationToken)
    {
        var entry = await hub.Session.Query<CatalogueEntry>().SingleOrDefaultAsync(e => e.Destination == destination && e.ProductCode == productCode && e.Current, cancellationToken);
        return entry is null ? null : ToItem(entry);
    }

    public async Task MirrorAsync(string sender, ProductPublishedV1 published, CancellationToken cancellationToken)
    {
        if (Deployments.CountryOf(sender) != published.Destination)
        {
            throw new InvalidOperationException($"{sender} may not publish products for {published.Destination}.");
        }

        var session = hub.Session;
        var existing = await session.Query<CatalogueEntry>().Where(e => e.Destination == published.Destination && e.ProductCode == published.ProductCode).ToListAsync(cancellationToken);
        if (existing.Any(e => e.ProductVersion > published.Version))
        {
            return;
        }

        foreach (var entry in existing)
        {
            entry.Current = false;
        }

        var same = existing.FirstOrDefault(e => e.ProductVersion == published.Version);
        if (same is not null)
        {
            same.Current = true;
            return;
        }

        await session.SaveAsync(CatalogueEntry.Create(Guid.CreateVersion7(), published.Destination, published.ProductCode, published.Version, published.Name, JsonSerializer.Serialize(published.Publication, Outbox.JsonOptions), published.PublishedAt), cancellationToken);
    }

    /// <summary>Keeps the newest carrier policy of each destination (FR-CRE-012). Only that destination's node may publish it.</summary>
    public async Task MirrorCarrierPolicyAsync(string sender, CarrierPolicyV1 policy, CancellationToken cancellationToken)
    {
        if (Deployments.CountryOf(sender) != policy.Destination)
        {
            throw new InvalidOperationException($"{sender} may not publish the carrier policy of {policy.Destination}.");
        }

        var session = hub.Session;
        var json = JsonSerializer.Serialize(policy, Outbox.JsonOptions);
        var entry = await session.GetAsync<CarrierPolicyEntry>(policy.Destination, NHibernate.LockMode.Upgrade, cancellationToken);
        if (entry is null)
        {
            await session.SaveAsync(CarrierPolicyEntry.Create(policy.Destination, policy.Version, json, policy.PublishedAt), cancellationToken);
        }
        else if (policy.Version > entry.PolicyVersion)
        {
            entry.PolicyVersion = policy.Version;
            entry.PolicyJson = json;
            entry.PublishedAt = policy.PublishedAt;
        }
    }

    public async Task<IReadOnlyList<CarrierPolicyV1>> CarrierPoliciesAsync(CancellationToken cancellationToken) =>
        (await hub.Session.Query<CarrierPolicyEntry>().OrderBy(e => e.Id).ToListAsync(cancellationToken))
            .Select(e => JsonSerializer.Deserialize<CarrierPolicyV1>(e.PolicyJson, Outbox.JsonOptions)!)
            .ToList();

    private static CatalogueItem ToItem(CatalogueEntry e) =>
        new(e.Destination, e.ProductCode, e.ProductVersion, e.Name, JsonSerializer.Deserialize<ProductPublication>(e.PublicationJson, Outbox.JsonOptions)!, e.PublishedAt);
}
