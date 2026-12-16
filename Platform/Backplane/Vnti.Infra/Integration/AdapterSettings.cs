using NHibernate;
using NHibernate.Linq;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Infra.Caching;
using ZiggyCreatures.Caching.Fusion;

namespace Vnti.Infra.Integration;

/// <summary>The settings in force for one adapter: on or off, and its timeout.</summary>
public sealed record EffectiveAdapterSetting(bool Enabled, TimeSpan Timeout, bool Overridden);

/// <summary>
/// Settings in force per adapter on a National Node (FR-ADM-001): the applied change when there is
/// one, the deployment declaration otherwise. Read through a short cache so every replica follows an
/// approved change within <see cref="Ttl"/>, or at once on every replica when Redis carries the
/// backplane (ADR-043); the replica that applied it sees it at once after commit.
/// </summary>
public sealed class AdapterSettingsCache(ISessionFactory store, AdapterRegistry registry, IFusionCache cache)
{
    public static readonly TimeSpan Ttl = TimeSpan.FromSeconds(10);

    private readonly FusionCacheEntryOptions Options = CacheKeys.Reference(Ttl, cache);

    public async Task<EffectiveAdapterSetting> GetAsync(string adapterId, CancellationToken cancellationToken) =>
        await cache.GetOrSetAsync<EffectiveAdapterSetting>(CacheKeys.AdapterSetting(adapterId), (_, ct) => LoadAsync(adapterId, ct), Options, cancellationToken);

    private async Task<EffectiveAdapterSetting> LoadAsync(string adapterId, CancellationToken cancellationToken)
    {
        using var session = store.OpenStatelessSession();
        var applied = await session.Query<AdapterSettingChange>()
            .Where(c => c.AdapterId == adapterId && c.Status == AdapterSettingStatus.Applied)
            .Select(c => new { c.Enabled, c.TimeoutSeconds })
            .FirstOrDefaultAsync(cancellationToken);
        return applied is null
            ? new EffectiveAdapterSetting(true, registry.TimeoutFor(adapterId), false)
            : new EffectiveAdapterSetting(applied.Enabled, TimeSpan.FromSeconds(applied.TimeoutSeconds), true);
    }

    public ValueTask InvalidateAsync(string adapterId) => cache.RemoveAsync(CacheKeys.AdapterSetting(adapterId));
}

/// <summary>Raised instead of calling a provider the country has switched off; callers treat it as unavailable.</summary>
public sealed class AdapterSuspendedException(string adapterId) : HttpRequestException($"Adapter '{adapterId}' is switched off by the country.")
{
    public string AdapterId { get; } = adapterId;
}
