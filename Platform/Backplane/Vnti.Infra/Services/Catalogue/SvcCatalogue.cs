using System.Text.Json;
using NHibernate;
using NHibernate.Linq;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Services.Messaging;
using Vnti.Infra.Caching;
using Vnti.Infra.EventHandlers;
using Vnti.Infra.Integration;
using Vnti.Infra.Messaging;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Attachments;
using Vnti.Infra.Services.Cards;
using Vnti.Infra.Services.Exchange;
using Vnti.Infra.Services.Financial;
using Vnti.Infra.Services.Identity;
using Vnti.Infra.Services.Notifications;
using Vnti.Infra.Services.Travellers;
using Vnti.Infra.Services.Trips;
using Vnti.Infra.Services.Trust;
using Vnti.Infra.Services.Wallet;
using Vnti.Infra.Settings;
using ZiggyCreatures.Caching.Fusion;

namespace Vnti.Infra.Services.Catalogue;

public sealed record CatalogueItem(string Destination, string ProductCode, int Version, string Name, ProductPublication Publication, DateTimeOffset PublishedAt);

/// <summary>
/// The traveller-facing reads of the catalogue mirror (ADR-043): every portal page and submission reads them, and they
/// change only when a node publishes. Cached for five minutes and removed after a mirror write commits. Loads open
/// their own session, because a background refresh can outlive the request that started it.
/// </summary>
public sealed class CatalogueCache(IFusionCache cache, ISessionFactory home)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);

    private readonly FusionCacheEntryOptions Options = CacheKeys.Reference(Lifetime, cache);

    public ValueTask<IReadOnlyList<CatalogueItem>> CurrentAsync(CancellationToken cancellationToken) =>
        cache.GetOrSetAsync<IReadOnlyList<CatalogueItem>>(CacheKeys.CurrentCatalogue, async (_, ct) =>
        {
            using var session = home.OpenStatelessSession();
            return (await session.Query<CatalogueEntry>().Where(e => e.Current).OrderBy(e => e.Destination).ThenBy(e => e.ProductCode).ToListAsync(ct))
                .Select(SvcCatalogue.ToItem).ToList();
        }, Options, cancellationToken);

    public ValueTask<IReadOnlyList<CountryProfileV1>> ProfilesAsync(CancellationToken cancellationToken) =>
        cache.GetOrSetAsync<IReadOnlyList<CountryProfileV1>>(CacheKeys.CountryProfiles, async (_, ct) =>
        {
            using var session = home.OpenStatelessSession();
            return (await session.Query<CountryProfileEntry>().OrderBy(e => e.Id).ToListAsync(ct))
                .Select(SvcCatalogue.ToProfile)
                .ToList();
        }, Options, cancellationToken);

    public ValueTask InvalidateCatalogueAsync(CancellationToken cancellationToken) => cache.RemoveAsync(CacheKeys.CurrentCatalogue, token: cancellationToken);

    public ValueTask InvalidateProfilesAsync(CancellationToken cancellationToken) => cache.RemoveAsync(CacheKeys.CountryProfiles, token: cancellationToken);
}

/// <summary>Home catalogue mirror (FR-CAT): read-only copies of what each node published. The node stays the authority.</summary>
public sealed class SvcCatalogue(UnitOfWork home, CatalogueCache cache)
{
    /// <summary>The products a traveller can apply for. A home approval product (ADR-049) is not one: the submission adds it.</summary>
    public async Task<IReadOnlyList<CatalogueItem>> ListCurrentAsync(CancellationToken cancellationToken) =>
        (await cache.CurrentAsync(cancellationToken)).Where(e => e.Publication.Kind != ProductKinds.HomeApproval).ToList();

    public async Task<CatalogueItem?> FindCurrentAsync(string destination, string productCode, CancellationToken cancellationToken) =>
        (await cache.CurrentAsync(cancellationToken)).FirstOrDefault(e => e.Destination == destination && e.ProductCode == productCode && e.Publication.Kind != ProductKinds.HomeApproval);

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
        home.AfterCommit(cache.InvalidateCatalogueAsync);
        var existing = await session.Query<CatalogueEntry>().Where(e => e.Destination == published.Destination && e.ProductCode == published.ProductCode).ToListAsync(cancellationToken);
        if (existing.Any(e => e.ProductVersion > published.Version))
        {
            return;
        }

        if (published.Withdrawn)
        {
            foreach (var entry in existing)
            {
                entry.Current = false;
            }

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

        home.AfterCommit(cache.InvalidateProfilesAsync);
        var entry = await home.Session.GetAsync<CountryProfileEntry>(profile.Country, global::NHibernate.LockMode.Upgrade, cancellationToken);
        if (entry is null)
        {
            entry = CountryProfileEntry.Create(profile.Country, profile.Participation, profile.HomeAttestation, profile.NationalityCode, profile.FastTrackLanes, profile.PublishedAt);
            entry.LaneRecognition = string.Join(',', profile.LaneRecognition ?? []);
            ApplyPreferences(entry, profile);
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
            ApplyPreferences(entry, profile);
        }
    }

    /// <summary>ADR-049 decision 9: the submission preferences; an unknown value keeps the default.</summary>
    private static void ApplyPreferences(CountryProfileEntry entry, CountryProfileV1 profile)
    {
        entry.AcceptsNonMemberNationals = profile.AcceptsNonMemberNationals;
        entry.PaymentMode = Vnti.Core.Domain.Constants.PaymentModes.IsKnown(profile.PaymentMode) ? profile.PaymentMode : null;
        entry.CardIssue = Vnti.Core.Domain.Constants.CardIssueModes.IsKnown(profile.CardIssue) ? profile.CardIssue : null;
        var rates = profile.ExchangeRates?.Where(r => r.Key.Length == 3 && r.Value > 0).ToDictionary(r => r.Key, r => r.Value);
        entry.ExchangeRatesJson = rates is { Count: > 0 } ? JsonSerializer.Serialize(rates, Outbox.JsonOptions) : null;
        entry.ReapplyAfterDays = Math.Clamp(profile.ReapplyAfterDays, 0, 3650);
        entry.TravellerPortalUrl = Uri.TryCreate(profile.TravellerPortalUrl, UriKind.Absolute, out var portal) && portal.Scheme is "https" or "http" ? portal.GetLeftPart(UriPartial.Authority) : null;
        entry.AcceptsPartiallyVerified = profile.AcceptsPartiallyVerified;
        entry.TrustsOtherConfirmations = profile.TrustsOtherConfirmations;
        entry.MinimumAge = Math.Clamp(profile.MinimumAge, 0, 30);
        entry.MinimumPassportValidityMonths = Math.Clamp(profile.MinimumPassportValidityMonths, 0, 24);
        entry.ChipPassportRequired = profile.ChipPassportRequired;
        entry.ClearanceWindowHours = Math.Clamp(profile.ClearanceWindowHours, 1, 168);
        var withheld = (profile.WithheldDocuments ?? []).Where(w => w.Length is > 3 and <= 43 && w[2] == ':' && !w.Contains(',', StringComparison.Ordinal)).Take(200).ToList();
        entry.WithheldDocuments = withheld.Count == 0 ? null : string.Join(',', withheld);
    }

    internal static CountryProfileV1 ToProfile(CountryProfileEntry e) =>
        new(e.Id, e.Participation, e.HomeAttestation, e.NationalityCode, e.FastTrackLanes, e.PublishedAt, e.LaneRecognition.Split(',', StringSplitOptions.RemoveEmptyEntries),
            e.AcceptsNonMemberNationals, e.PaymentMode, null,
            e.ExchangeRatesJson is null ? null : JsonSerializer.Deserialize<Dictionary<string, decimal>>(e.ExchangeRatesJson, Outbox.JsonOptions), e.CardIssue, e.ReapplyAfterDays, e.TravellerPortalUrl,
            e.AcceptsPartiallyVerified, e.TrustsOtherConfirmations, e.MinimumAge, e.MinimumPassportValidityMonths, e.ChipPassportRequired, e.ClearanceWindowHours,
            e.WithheldDocuments?.Split(',', StringSplitOptions.RemoveEmptyEntries));

    /// <summary>A country's published profile, or null when it has not published one.</summary>
    public async Task<CountryProfileV1?> ProfileAsync(string country, CancellationToken cancellationToken) =>
        (await cache.ProfilesAsync(cancellationToken)).FirstOrDefault(p => p.Country == country);

    /// <summary>ADR-049: the current home approval product of a country, if it publishes one.</summary>
    public async Task<CatalogueItem?> HomeApprovalProductAsync(string country, CancellationToken cancellationToken) =>
        (await cache.CurrentAsync(cancellationToken)).Where(e => e.Destination == country && e.Publication.Kind == ProductKinds.HomeApproval).OrderBy(e => e.ProductCode, StringComparer.Ordinal).FirstOrDefault();

    public async Task<IReadOnlyList<CountryProfileV1>> CountryProfilesAsync(CancellationToken cancellationToken) => await cache.ProfilesAsync(cancellationToken);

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
        var entry = await session.GetAsync<CarrierPolicyEntry>(policy.Destination, global::NHibernate.LockMode.Upgrade, cancellationToken);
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

    internal static CatalogueItem ToItem(CatalogueEntry e) =>
        new(e.Destination, e.ProductCode, e.ProductVersion, e.Name, JsonSerializer.Deserialize<ProductPublication>(e.PublicationJson, Outbox.JsonOptions)!, e.PublishedAt);
}
