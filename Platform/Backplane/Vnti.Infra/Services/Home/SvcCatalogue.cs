using System.Text.Json;
using NHibernate.Linq;
using Vnti.Core.Domain.Catalogue;
using Vnti.Core.Domain.Travellers;
using Vnti.Core.Services.Messaging;
using Vnti.Infra.Messaging;
using Vnti.Infra.Persistence;

namespace Vnti.Infra.Services.Home;

public sealed record CatalogueItem(string Destination, string ProductCode, int Version, string Name, ProductPublication Publication, DateTimeOffset PublishedAt);

/// <summary>Home catalogue mirror (FR-CAT): read-only copies of what each node published. The node stays the authority.</summary>
public sealed class SvcCatalogue(UnitOfWork home)
{
    public async Task<IReadOnlyList<CatalogueItem>> ListCurrentAsync(CancellationToken cancellationToken) =>
        (await home.Session.Query<CatalogueEntry>().Where(e => e.Current).OrderBy(e => e.Destination).ThenBy(e => e.ProductCode).ToListAsync(cancellationToken))
        .Select(ToItem).ToList();

    public async Task<CatalogueItem?> FindCurrentAsync(string destination, string productCode, CancellationToken cancellationToken)
    {
        var entry = await home.Session.Query<CatalogueEntry>().SingleOrDefaultAsync(e => e.Destination == destination && e.ProductCode == productCode && e.Current, cancellationToken);
        return entry is null ? null : ToItem(entry);
    }

    public async Task MirrorAsync(string sender, ProductPublishedV1 published, CancellationToken cancellationToken)
    {
        if (Deployments.CountryOf(sender) != published.Destination)
        {
            throw new InvalidOperationException($"{sender} may not publish products for {published.Destination}.");
        }

        if (published.Publication.ContentProblems() is { Count: > 0 } problems)
        {
            throw new InvalidOperationException($"{sender} published {published.ProductCode} v{published.Version} with content a traveller may not be shown: {problems[0]}");
        }

        var session = home.Session;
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

    /// <summary>Keeps the newest profile of each country (ADR-028). Only that country's node may publish it.</summary>
    public async Task MirrorCountryProfileAsync(string sender, CountryProfileV1 profile, CancellationToken cancellationToken)
    {
        if (Deployments.CountryOf(sender) != profile.Country)
        {
            throw new InvalidOperationException($"{sender} may not publish the profile of {profile.Country}.");
        }

        if (!ParticipationTiers.IsKnown(profile.Participation) || (profile.HomeAttestation && profile.NationalityCode is not { Length: 3 }))
        {
            throw new InvalidOperationException($"Invalid country profile from {sender}.");
        }

        var entry = await home.Session.GetAsync<CountryProfileEntry>(profile.Country, NHibernate.LockMode.Upgrade, cancellationToken);
        if (entry is null)
        {
            entry = CountryProfileEntry.Create(profile.Country, profile.Participation, profile.HomeAttestation, profile.NationalityCode, profile.FastTrackLanes, profile.PublishedAt);
            entry.LaneRecognition = string.Join(',', profile.LaneRecognition ?? []);
            await home.Session.SaveAsync(entry, cancellationToken);
        }
        else if (profile.PublishedAt >= entry.PublishedAt)
        {
            entry.Participation = profile.Participation;
            entry.HomeAttestation = profile.HomeAttestation;
            entry.NationalityCode = profile.NationalityCode;
            entry.FastTrackLanes = profile.FastTrackLanes;
            entry.LaneRecognition = string.Join(',', profile.LaneRecognition ?? []);
            entry.PublishedAt = profile.PublishedAt;
        }
    }

    public async Task<IReadOnlyList<CountryProfileV1>> CountryProfilesAsync(CancellationToken cancellationToken) =>
        (await home.Session.Query<CountryProfileEntry>().OrderBy(e => e.Id).ToListAsync(cancellationToken))
            .Select(e => new CountryProfileV1(e.Id, e.Participation, e.HomeAttestation, e.NationalityCode, e.FastTrackLanes, e.PublishedAt, e.LaneRecognition.Split(',', StringSplitOptions.RemoveEmptyEntries))).ToList();

    /// <summary>A country that has not published a profile takes applications (the pilot default before ADR-028).</summary>
    public async Task<bool> TakesApplicationsAsync(string country, CancellationToken cancellationToken) =>
        await home.Session.GetAsync<CountryProfileEntry>(country, cancellationToken) is not { } entry || entry.Participation == ParticipationTiers.Full;

    /// <summary>The participating country that attests holders of passports of this nationality, if one does.</summary>
    public async Task<CountryProfileEntry?> HomeCountryForAsync(string nationality, CancellationToken cancellationToken) =>
        string.IsNullOrEmpty(nationality)
            ? null
            : await home.Session.Query<CountryProfileEntry>().FirstOrDefaultAsync(e => e.HomeAttestation && e.NationalityCode == nationality, cancellationToken);

    /// <summary>The publication of a product version, current or earlier (for benefits shown on the combined card).</summary>
    public async Task<ProductPublication?> PublicationAsync(string destination, string productCode, int version, CancellationToken cancellationToken)
    {
        var entry = await home.Session.Query<CatalogueEntry>().FirstOrDefaultAsync(e => e.Destination == destination && e.ProductCode == productCode && e.ProductVersion == version, cancellationToken);
        return entry is null ? null : ToItem(entry).Publication;
    }

    /// <summary>Keeps the newest carrier policy of each destination (FR-CRE-012). Only that destination's node may publish it.</summary>
    public async Task MirrorCarrierPolicyAsync(string sender, CarrierPolicyV1 policy, CancellationToken cancellationToken)
    {
        if (Deployments.CountryOf(sender) != policy.Destination)
        {
            throw new InvalidOperationException($"{sender} may not publish the carrier policy of {policy.Destination}.");
        }

        var session = home.Session;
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
        (await home.Session.Query<CarrierPolicyEntry>().OrderBy(e => e.Id).ToListAsync(cancellationToken))
            .Select(e => JsonSerializer.Deserialize<CarrierPolicyV1>(e.PolicyJson, Outbox.JsonOptions)!)
            .ToList();

    private static CatalogueItem ToItem(CatalogueEntry e) =>
        new(e.Destination, e.ProductCode, e.ProductVersion, e.Name, JsonSerializer.Deserialize<ProductPublication>(e.PublicationJson, Outbox.JsonOptions)!, e.PublishedAt);
}
