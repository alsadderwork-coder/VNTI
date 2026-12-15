using System.Collections.Concurrent;
using NHibernate;
using NHibernate.Linq;
using Vnti.Core.Domain.Integrations;

namespace Vnti.Infra.Providers;

/// <summary>The settings in force for one adapter: on or off, and its timeout.</summary>
public sealed record EffectiveAdapterSetting(bool Enabled, TimeSpan Timeout, bool Overridden);

/// <summary>
/// Settings in force per adapter on a National Node (FR-ADM-001): the applied change when there is
/// one, the deployment declaration otherwise. Read through a short cache so every replica follows an
/// approved change within <see cref="Ttl"/>; the replica that applied it sees it at once.
/// </summary>
public sealed class AdapterSettingsCache(ISessionFactory store, AdapterRegistry registry, TimeProvider timeProvider)
{
    public static readonly TimeSpan Ttl = TimeSpan.FromSeconds(10);
    private readonly ConcurrentDictionary<string, (EffectiveAdapterSetting Setting, DateTimeOffset ReadAt)> cache = new(StringComparer.Ordinal);

    public async Task<EffectiveAdapterSetting> GetAsync(string adapterId, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        if (cache.TryGetValue(adapterId, out var hit) && now - hit.ReadAt < Ttl)
        {
            return hit.Setting;
        }

        using var session = store.OpenStatelessSession();
        var applied = await session.Query<AdapterSettingChange>()
            .Where(c => c.AdapterId == adapterId && c.Status == AdapterSettingStatus.Applied)
            .Select(c => new { c.Enabled, c.TimeoutSeconds })
            .FirstOrDefaultAsync(cancellationToken);
        var setting = applied is null
            ? new EffectiveAdapterSetting(true, registry.TimeoutFor(adapterId), false)
            : new EffectiveAdapterSetting(applied.Enabled, TimeSpan.FromSeconds(applied.TimeoutSeconds), true);
        cache[adapterId] = (setting, now);
        return setting;
    }

    public void Invalidate(string adapterId) => cache.TryRemove(adapterId, out _);
}

/// <summary>Raised instead of calling a provider the country has switched off; callers treat it as unavailable.</summary>
public sealed class AdapterSuspendedException(string adapterId) : HttpRequestException($"Adapter '{adapterId}' is switched off by the country.")
{
    public string AdapterId { get; } = adapterId;
}
