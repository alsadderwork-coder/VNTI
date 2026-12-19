using Npgsql;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Enums;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;

namespace Vnti.IntegrationTests.Persistence;

public sealed class MigrationAndMappingTests(PostgresFixture db)
{
    [Theory]
    [InlineData(StoreKind.Home)]
    [InlineData(StoreKind.Vault)]
    [InlineData(StoreKind.Node)]
    public void Generated_mappings_match_the_migrated_schema(StoreKind store)
    {
        var connection = store switch
        {
            StoreKind.Home => db.Home,
            StoreKind.Vault => db.Vault,
            _ => db.NodeSa,
        };

        // SchemaAutoAction.Validate makes the factory fail when a mapped table or column is missing or mistyped.
        using var factory = SessionFactoryBuilder.Build(store, connection);
        Assert.NotNull(factory);
    }

    [Fact]
    public async Task Running_migrations_again_applies_nothing()
    {
        var applied = await new SqlMigrator(StoreKind.Node, db.NodeSa, CountryCode.Parse("JM")).MigrateAsync(TestContext.Current.CancellationToken);
        Assert.Empty(applied);
    }

    [Fact]
    public async Task A_changed_script_that_was_already_applied_stops_the_run()
    {
        var connection = await db.CreateNodeDatabaseAsync("JM");
        await using (var conn = new NpgsqlConnection(connection))
        {
            await conn.OpenAsync(TestContext.Current.CancellationToken);
            await using var command = new NpgsqlCommand("UPDATE schema_migrations SET checksum = 'changed'", conn);
            await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new SqlMigrator(StoreKind.Node, connection, CountryCode.Parse("JM")).MigrateAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Home_schema_starts_without_session_factory_side_effects()
    {
        var connection = await db.CreateEmptyDatabaseAsync($"vnti_unmigrated_{Guid.NewGuid():N}");
        // No SchemaUpdate anywhere: an unmigrated database makes the factory fail instead of being changed.
        Assert.ThrowsAny<Exception>(() => SessionFactoryBuilder.Build(StoreKind.Home, connection));
        await using var conn = new NpgsqlConnection(connection);
        await conn.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand("SELECT count(*) FROM information_schema.tables WHERE table_schema = 'public'", conn);
        Assert.Equal(0L, (long)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!);
    }

    [Theory]
    [InlineData(StoreKind.Node, "movement_discrepancy")]
    [InlineData(StoreKind.Node, "home_attestation_case")]
    [InlineData(StoreKind.Vault, "home_attestation_record")]
    public async Task Tables_of_withdrawn_functions_are_gone(StoreKind store, string table)
    {
        // AT-088 (FR-OPS-022, O39): Node 0052 and Vault 0034 drop them with their rows.
        await using var conn = new NpgsqlConnection(store == StoreKind.Vault ? db.Vault : db.NodeSa);
        await conn.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand("SELECT to_regclass(@table) IS NULL", conn);
        command.Parameters.AddWithValue("table", "public." + table);
        Assert.True((bool)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!);
    }
}
