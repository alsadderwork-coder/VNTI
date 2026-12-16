using System.Collections.Concurrent;

namespace Vnti.Contracts.Federation;

/// <summary>Remembers accepted message ids until they expire, so a captured envelope cannot be replayed.</summary>
public interface IReplayCache
{
    /// <summary>Returns false when the key was already registered and has not expired.</summary>
    bool TryRegister(string key, DateTimeOffset expiresAt);
}

/// <summary>
/// Single-process replay cache for the spike and for tests. A deployment with several replicas needs a
/// shared store (PostgreSQL table with a unique key, planned for M0b-2).
/// </summary>
public sealed class InMemoryReplayCache(TimeProvider timeProvider) : IReplayCache
{
    private readonly ConcurrentDictionary<string, DateTimeOffset> _seen = new(StringComparer.Ordinal);

    public bool TryRegister(string key, DateTimeOffset expiresAt)
    {
        var now = timeProvider.GetUtcNow();
        foreach (var (seenKey, seenExpiry) in _seen)
        {
            if (seenExpiry < now)
            {
                _seen.TryRemove(seenKey, out _);
            }
        }

        return _seen.TryAdd(key, expiresAt);
    }
}

/// <summary>
/// Used by hosts whose durable inbox enforces at-most-once processing inside the handling
/// transaction (ADR-023 addendum). A redelivered message passes envelope verification and is then
/// recognised by its stable message id, which survives restarts and works across replicas.
/// </summary>
public sealed class DurableInboxReplayPolicy : IReplayCache
{
    public bool TryRegister(string key, DateTimeOffset expiresAt) => true;
}
