using ZiggyCreatures.Caching.Fusion;

namespace Vnti.Infra.Caching;

/// <summary>
/// What VNTI keeps in the cache (ADR-043) and for how long. Only data that is the same for every caller and changes
/// through an audited action is cached; that action removes the entry after its transaction commits, and with Redis
/// on the backplane removes it on every replica. Traveller records, decisions, authorisation status and revocation
/// are never cached: they are read from the store on every request.
/// </summary>
public static class CacheKeys
{
    /// <summary>The settings version in force on this deployment.</summary>
    public const string ActiveCountrySettings = "settings:active";

    /// <summary>The current products of every destination, as the home's catalogue mirror holds them.</summary>
    public const string CurrentCatalogue = "catalogue:current";

    /// <summary>The newest profile of every participating country (ADR-028).</summary>
    public const string CountryProfiles = "catalogue:profiles";

    /// <summary>ADR-098: the version of the terms travellers agree to now.</summary>
    public const string TermsVersion = "shared-content:terms";

    public static string AdapterSetting(string adapterId) => $"adapter:{adapterId}";

    /// <summary>
    /// The longest an entry lives in a cache without a backplane. A deployment runs as two processes (Main and
    /// Integration, ADR-044) that share its database; without Redis a removal in one cannot reach the other, so each
    /// process re-reads within this time instead.
    /// </summary>
    public static readonly TimeSpan UnsharedLifetime = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Entries whose source changes only through an explicit, invalidating action. Without a backplane the duration
    /// is capped at <see cref="UnsharedLifetime"/>.
    /// </summary>
    public static FusionCacheEntryOptions Reference(TimeSpan duration, IFusionCache cache)
    {
        ArgumentNullException.ThrowIfNull(cache);
        return Reference(cache.HasBackplane || duration <= UnsharedLifetime ? duration : UnsharedLifetime);
    }

    /// <summary>Entries whose source changes only through an explicit, invalidating action.</summary>
    public static FusionCacheEntryOptions Reference(TimeSpan duration) => new()
    {
        Duration = duration,
        // Serve the last good value for up to an hour if the store cannot be read (AMAN's fail-safe settings).
        IsFailSafeEnabled = true,
        FailSafeMaxDuration = TimeSpan.FromHours(1),
        FailSafeThrottleDuration = TimeSpan.FromSeconds(30),
        // Refresh in the background shortly before expiry, so readers do not wait for the store.
        EagerRefreshThreshold = 0.9f,
        FactoryHardTimeout = TimeSpan.FromSeconds(30),
    };
}
