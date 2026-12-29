using Npgsql;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Enums;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Services.Audit;

namespace Vnti.IntegrationTests.Persistence;

public sealed class AuditChainTests(PostgresFixture db)
{
    private static readonly AuditEntry Entry = new("synthetic-officer", "case.read", AuditOutcomes.Succeeded);

    private static SvcAudit Trail(string connection, string country) =>
        new(SessionFactoryBuilder.Build(StoreKind.Node, connection), StoreKind.Node, CountryCode.Parse(country), TimeProvider.System);

    [Fact]
    public async Task Appended_events_form_an_intact_chain()
    {
        var trail = Trail(await db.CreateNodeDatabaseAsync("JM"), "JM");
        for (var i = 0; i < 5; i++)
        {
            await trail.AppendAsync(Entry with { TargetId = $"case-{i}" }, TestContext.Current.CancellationToken);
        }

        var result = await trail.VerifyAsync(TestContext.Current.CancellationToken);
        Assert.True(result.IsIntact, result.Problem);
        Assert.Equal(5, result.EventsChecked);
    }

    [Fact]
    public async Task Concurrent_appends_are_serialised_into_one_chain()
    {
        var trail = Trail(await db.CreateNodeDatabaseAsync("JM"), "JM");
        await Task.WhenAll(Enumerable.Range(0, 20).Select(i => trail.AppendAsync(Entry with { TargetId = $"case-{i}" }, TestContext.Current.CancellationToken)));

        var result = await trail.VerifyAsync(TestContext.Current.CancellationToken);
        Assert.True(result.IsIntact, result.Problem);
        Assert.Equal(20, result.EventsChecked);
        Assert.Equal(20, (await trail.GetHeadAsync(TestContext.Current.CancellationToken)).LastSequence);
    }

    [Fact]
    public async Task A_chain_that_grows_while_it_is_verified_is_still_intact()
    {
        var ct = TestContext.Current.CancellationToken;
        var trail = Trail(await db.CreateNodeDatabaseAsync("JM"), "JM");
        var appending = Task.WhenAll(Enumerable.Range(0, 4).Select(async _ =>
        {
            for (var i = 0; i < 100; i++)
            {
                await trail.AppendAsync(Entry, ct);
            }
        }));
        while (!appending.IsCompleted)
        {
            var result = await trail.VerifyAsync(ct);
            Assert.True(result.IsIntact, result.Problem);
        }

        await appending;
        Assert.Equal(400, (await trail.VerifyAsync(ct)).EventsChecked);
    }

    /// <summary>A unit of work keeps its session across commits; meanwhile the deployment's other process may append (ADR-044).</summary>
    [Fact]
    public async Task A_unit_of_work_with_several_commits_continues_after_events_of_another_process()
    {
        var ct = TestContext.Current.CancellationToken;
        var connection = await db.CreateNodeDatabaseAsync("JM");
        var factory = SessionFactoryBuilder.Build(StoreKind.Node, connection);
        var trail = new SvcAudit(factory, StoreKind.Node, CountryCode.Parse("JM"), TimeProvider.System);
        using var unitOfWork = new UnitOfWork(factory);
        await trail.AppendAsync(unitOfWork.Session, Entry with { TargetId = "first commit" }, ct);
        await trail.AppendAsync(unitOfWork.Session, Entry with { TargetId = "same transaction" }, ct);
        await unitOfWork.CommitAsync(ct);

        await Trail(connection, "JM").AppendAsync(Entry with { TargetId = "other process" }, ct);

        await trail.AppendAsync(unitOfWork.Session, Entry with { TargetId = "second commit" }, ct);
        await unitOfWork.CommitAsync(ct);
        var result = await trail.VerifyAsync(ct);
        Assert.True(result.IsIntact, result.Problem);
        Assert.Equal(4, result.EventsChecked);
    }

    [Fact]
    public async Task Update_and_delete_are_refused_by_the_database()
    {
        var connection = await db.CreateNodeDatabaseAsync("JM");
        await Trail(connection, "JM").AppendAsync(Entry, TestContext.Current.CancellationToken);

        await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(connection, "UPDATE audit_event SET reason = 'edited'"));
        await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(connection, "DELETE FROM audit_event"));
        await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(connection, "TRUNCATE audit_event"));
    }

    [Fact]
    public async Task Verification_detects_a_modified_row()
    {
        var connection = await db.CreateNodeDatabaseAsync("JM");
        var trail = Trail(connection, "JM");
        for (var i = 0; i < 3; i++)
        {
            await trail.AppendAsync(Entry with { TargetId = $"case-{i}" }, TestContext.Current.CancellationToken);
        }

        // Simulates an attacker with owner rights who bypasses the append-only trigger.
        await ExecuteAsync(connection, """
            ALTER TABLE audit_event DISABLE TRIGGER audit_event_append_only;
            UPDATE audit_event SET reason = 'covered up' WHERE sequence = 2;
            ALTER TABLE audit_event ENABLE TRIGGER audit_event_append_only;
            """);

        var result = await trail.VerifyAsync(TestContext.Current.CancellationToken);
        Assert.False(result.IsIntact);
        Assert.Equal(2, result.FirstBrokenSequence);
    }

    [Fact]
    public async Task Verification_detects_a_removed_tail()
    {
        var connection = await db.CreateNodeDatabaseAsync("JM");
        var trail = Trail(connection, "JM");
        for (var i = 0; i < 3; i++)
        {
            await trail.AppendAsync(Entry, TestContext.Current.CancellationToken);
        }

        await ExecuteAsync(connection, """
            ALTER TABLE audit_event DISABLE TRIGGER audit_event_append_only;
            DELETE FROM audit_event WHERE sequence = 3;
            ALTER TABLE audit_event ENABLE TRIGGER audit_event_append_only;
            """);

        Assert.False((await trail.VerifyAsync(TestContext.Current.CancellationToken)).IsIntact);
    }

    [Fact]
    public async Task Misrouted_insert_into_a_node_database_fails_on_the_country_check()
    {
        var trail = Trail(await db.CreateNodeDatabaseAsync("JM"), "JM");
        var error = await Assert.ThrowsAnyAsync<Exception>(() => trail.AppendAsync(Entry with { CountryCode = "TT" }, TestContext.Current.CancellationToken));
        var postgres = error as PostgresException ?? error.InnerException as PostgresException;
        Assert.NotNull(postgres);
        Assert.Equal(PostgresErrorCodes.CheckViolation, postgres.SqlState);
    }

    private static async Task ExecuteAsync(string connection, string sql)
    {
        await using var conn = new NpgsqlConnection(connection);
        await conn.OpenAsync();
        await using var command = new NpgsqlCommand(sql, conn);
        await command.ExecuteNonQueryAsync();
    }
}
