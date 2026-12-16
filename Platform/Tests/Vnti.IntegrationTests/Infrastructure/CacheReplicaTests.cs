using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Vnti.Core.Domain.Enums;
using Vnti.Di;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using ZiggyCreatures.Caching.Fusion;

namespace Vnti.IntegrationTests.Infrastructure;

/// <summary>ADR-043: what two replicas of one deployment see through Redis, and when cache removal runs.</summary>
public sealed class CacheReplicaTests(PostgresFixture db, RedisKafkaFixture infrastructure) : IClassFixture<RedisKafkaFixture>
{
    [Fact]
    public async Task A_removal_on_one_replica_reaches_the_other_through_the_backplane()
    {
        var ct = TestContext.Current.CancellationToken;
        var deployment = $"node:T{Guid.NewGuid():N}"[..12];
        await using var replicaA = Replica(deployment);
        await using var replicaB = Replica(deployment);
        var cacheA = replicaA.GetRequiredService<IFusionCache>();
        var cacheB = replicaB.GetRequiredService<IFusionCache>();
        await Task.Delay(TimeSpan.FromSeconds(1), ct); // backplane subscriptions

        var loads = 0;
        ValueTask<string> Load(string value) { loads++; return ValueTask.FromResult(value); }
        Assert.Equal("v1", await cacheA.GetOrSetAsync<string>("settings:active", async (_, _) => await Load("v1"), token: ct));
        // B finds A's value in Redis (L2) without loading it. The L2 write runs in the background, so wait for it.
        Assert.Equal("v1", await PilotStackWait(async () => (await cacheB.TryGetAsync<string>("settings:active", token: ct)).GetValueOrDefault("missing")!, "v1"));
        Assert.Equal(1, loads);

        await cacheB.RemoveAsync("settings:active", token: ct);
        var seen = await PilotStackWait(async () => await cacheA.GetOrSetAsync<string>("settings:active", async (_, _) => await Load("v2"), token: ct), "v2");
        Assert.Equal("v2", seen);

        // Another deployment sharing the Redis server sees none of it.
        await using var other = Replica($"node:O{Guid.NewGuid():N}"[..12]);
        Assert.Equal("own", await other.GetRequiredService<IFusionCache>().GetOrSetAsync<string>("settings:active", async (_, _) => await Load("own"), token: ct));
    }

    [Fact]
    public async Task After_commit_work_runs_only_after_a_successful_commit()
    {
        var ct = TestContext.Current.CancellationToken;
        var connection = await db.CreateNodeDatabaseAsync("JM");
        using var factory = SessionFactoryBuilder.Build(StoreKind.Node, connection);
        var ran = 0;

        using (var rolledBack = new UnitOfWork(factory))
        {
            _ = rolledBack.Session;
            rolledBack.AfterCommit(_ => { ran++; return ValueTask.CompletedTask; });
        }

        Assert.Equal(0, ran);

        using var committed = new UnitOfWork(factory);
        _ = committed.Session;
        committed.AfterCommit(_ => { ran++; return ValueTask.CompletedTask; });
        await committed.CommitAsync(ct);
        await committed.CommitAsync(ct);
        Assert.Equal(1, ran);
    }

    private ServiceProvider Replica(string deploymentId)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Redis:IsEnabled"] = "true",
            ["Redis:ConnectionString"] = infrastructure.Redis.GetConnectionString(),
        }).Build();
        var services = new ServiceCollection();
        services.AddLogging(l => l.SetMinimumLevel(LogLevel.Warning));
        services.AddVntiCache(configuration, deploymentId);
        return services.BuildServiceProvider();
    }

    private static async Task<string> PilotStackWait(Func<Task<string>> probe, string expected)
    {
        for (var i = 0; i < 50; i++)
        {
            var value = await probe();
            if (value == expected)
            {
                return value;
            }

            await Task.Delay(100);
        }

        return await probe();
    }
}
