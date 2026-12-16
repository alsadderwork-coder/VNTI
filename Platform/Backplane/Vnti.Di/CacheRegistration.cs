using System.Text.Json;
using Microsoft.Extensions.Caching.StackExchangeRedis;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using StackExchange.Redis;
using ZiggyCreatures.Caching.Fusion;
using ZiggyCreatures.Caching.Fusion.Backplane.StackExchangeRedis;
using ZiggyCreatures.Caching.Fusion.Serialization.SystemTextJson;

namespace Vnti.Di;

/// <summary>Redis settings, with AMAN's key names (Aman.Di): off unless <see cref="IsEnabled"/>.</summary>
public sealed class RedisOptions
{
    public const string Section = "Redis";

    public bool IsEnabled { get; init; }

    public string? ConnectionString { get; init; }

    public int DatabaseNumber { get; init; }

    public string? Username { get; init; }

    public string? Password { get; init; }

    public ConfigurationOptions ToConfigurationOptions(string clientName)
    {
        if (string.IsNullOrWhiteSpace(ConnectionString))
        {
            throw new InvalidOperationException("Redis:ConnectionString is required when Redis:IsEnabled is true.");
        }

        var options = ConfigurationOptions.Parse(ConnectionString);
        options.DefaultDatabase = DatabaseNumber;
        options.ClientName = clientName;
        // Start even if Redis is down; FusionCache then serves from memory and the circuit breaker retries later.
        options.AbortOnConnectFail = false;
        if (!string.IsNullOrWhiteSpace(Username))
        {
            options.User = Username;
        }

        if (!string.IsNullOrWhiteSpace(Password))
        {
            options.Password = Password;
        }

        return options;
    }
}

/// <summary>
/// ADR-043. Always an in-memory FusionCache (L1), so a single-instance demo is fast without Redis. With Redis:IsEnabled
/// the same cache adds Redis as L2 (shared by replicas, warm after restarts) and a Redis backplane, so a removal on one
/// replica reaches every replica at once. One multiplexer serves both. Keys are prefixed with the deployment id so
/// several deployments may share one Redis server.
/// </summary>
public static class CacheRegistration
{
    public static IServiceCollection AddVntiCache(this IServiceCollection services, IConfiguration configuration, string deploymentId)
    {
        var redis = configuration.GetSection(RedisOptions.Section).Get<RedisOptions>() ?? new RedisOptions();
        services.AddSingleton(redis);
        var prefix = $"vnti:{deploymentId}:";
        var builder = services.AddFusionCache()
            .WithOptions(options =>
            {
                options.BackplaneChannelPrefix = $"vnti-{deploymentId}";
                options.DistributedCacheCircuitBreakerDuration = TimeSpan.FromSeconds(2);
                options.BackplaneCircuitBreakerDuration = TimeSpan.FromSeconds(2);
            })
            .WithCacheKeyPrefix(prefix)
            .WithDefaultEntryOptions(new FusionCacheEntryOptions
            {
                Duration = TimeSpan.FromMinutes(5),
                IsFailSafeEnabled = true,
                FailSafeMaxDuration = TimeSpan.FromHours(1),
                FactoryHardTimeout = TimeSpan.FromSeconds(30),
                // Redis answers in well under a millisecond on a local network; never let a slow Redis slow a request.
                DistributedCacheSoftTimeout = TimeSpan.FromMilliseconds(250),
                DistributedCacheHardTimeout = TimeSpan.FromSeconds(2),
                AllowBackgroundDistributedCacheOperations = true,
                AllowBackgroundBackplaneOperations = true,
            });

        if (!redis.IsEnabled)
        {
            return services;
        }

        // Registered as an instance so the container does not dispose the connection before the cache unsubscribes.
        var connection = new RedisConnection(redis.ToConfigurationOptions($"vnti-{deploymentId}"));
        services.AddSingleton(connection);
        builder
            .WithSerializer(new FusionCacheSystemTextJsonSerializer(new JsonSerializerOptions(JsonSerializerDefaults.Web)))
            .WithDistributedCache(new RedisCache(new RedisCacheOptions { ConnectionMultiplexerFactory = connection.GetAsync }))
            .WithBackplane(new RedisBackplane(new RedisBackplaneOptions { ConnectionMultiplexerFactory = connection.GetAsync }));
        services.AddHealthChecks().AddCheck<RedisHealthCheck>("redis", tags: ["ready"]);
        return services;
    }
}

/// <summary>One Redis connection per process, opened on first use and shared by the cache, the backplane and readiness.</summary>
public sealed class RedisConnection(ConfigurationOptions options)
{
    private readonly Lazy<Task<IConnectionMultiplexer>> connection = new(async () => await ConnectionMultiplexer.ConnectAsync(options));

    public Task<IConnectionMultiplexer> GetAsync() => connection.Value;
}

/// <summary>Readiness: Redis answers a PING. Degraded, not unhealthy, because the cache still serves from memory.</summary>
public sealed class RedisHealthCheck(RedisConnection redis) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            var latency = await (await redis.GetAsync()).GetDatabase().PingAsync();
            return HealthCheckResult.Healthy($"ping {latency.TotalMilliseconds:0.0} ms");
        }
        catch (Exception e) when (e is RedisException or TimeoutException)
        {
            return HealthCheckResult.Degraded("Redis unreachable; serving from memory", e);
        }
    }
}
