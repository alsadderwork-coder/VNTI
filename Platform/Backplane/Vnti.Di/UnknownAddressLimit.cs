using System.Threading.RateLimiting;

namespace Vnti.Di;

/// <summary>
/// ADR-096: how many sign-ins with an address that has no account one internet address may try in a minute. Lower than the
/// limit for all sign-ins, since each one tells that the address is not registered. Counted per process.
/// </summary>
public sealed class UnknownAddressLimit(int perMinute) : IDisposable
{
    private readonly PartitionedRateLimiter<string> limiter = PartitionedRateLimiter.Create<string, string>(from => RateLimitPartition.GetFixedWindowLimiter(from,
        _ => new FixedWindowRateLimiterOptions { PermitLimit = Math.Max(1, perMinute), Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));

    public bool Reached(string from) => limiter.GetStatistics(from) is { CurrentAvailablePermits: 0 };

    public void Count(string from) => limiter.AttemptAcquire(from).Dispose();

    public void Dispose() => limiter.Dispose();
}
