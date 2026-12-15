using Vnti.Core.Domain.Shared;
using Vnti.Infra.Persistence;
using Vnti.Infra.Services.Node;

namespace Vnti.IntegrationTests.Persistence;

/// <summary>Two session factories on one database stand in for two replicas of a node.</summary>
public sealed class ReplicaSafetyTests(PostgresFixture db)
{
    [Fact]
    public async Task Only_one_replica_holds_a_job_lease_and_it_is_released_on_dispose()
    {
        var ct = TestContext.Current.CancellationToken;
        var connection = await db.CreateNodeDatabaseAsync("SA");
        var replicaA = SessionFactoryBuilder.Build(StoreKind.Node, connection);
        var replicaB = SessionFactoryBuilder.Build(StoreKind.Node, connection);

        var held = await JobLease.TryAcquireAsync(replicaA, "node-jobs", ct);
        Assert.NotNull(held);
        Assert.Null(await JobLease.TryAcquireAsync(replicaB, "node-jobs", ct));
        await using (var other = await JobLease.TryAcquireAsync(replicaB, "retention", ct))
        {
            Assert.NotNull(other);
        }

        await held.DisposeAsync();
        await using var next = await JobLease.TryAcquireAsync(replicaB, "node-jobs", ct);
        Assert.NotNull(next);
    }

    [Fact]
    public async Task A_client_assertion_is_accepted_once_across_replicas()
    {
        var ct = TestContext.Current.CancellationToken;
        var connection = await db.CreateNodeDatabaseAsync("SA");
        var expires = DateTimeOffset.UtcNow.AddMinutes(2);

        async Task<bool> UseOn(NHibernate.ISessionFactory replica, string key)
        {
            var unitOfWork = new UnitOfWork(replica);
            var used = await new AssertionReplayGuard(unitOfWork, TimeProvider.System).TryUseAsync(key, expires, ct);
            await unitOfWork.CommitAsync(ct);
            return used;
        }

        var replicaA = SessionFactoryBuilder.Build(StoreKind.Node, connection);
        var replicaB = SessionFactoryBuilder.Build(StoreKind.Node, connection);
        Assert.True(await UseOn(replicaA, "carrier-sa|jti-1"));
        Assert.False(await UseOn(replicaB, "carrier-sa|jti-1"));
        Assert.True(await UseOn(replicaB, "carrier-sa|jti-2"));
    }
}
