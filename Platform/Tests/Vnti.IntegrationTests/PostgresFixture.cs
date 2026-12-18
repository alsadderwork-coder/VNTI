using Npgsql;
using Testcontainers.PostgreSql;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Enums;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;

[assembly: AssemblyFixture(typeof(Vnti.IntegrationTests.PostgresFixture))]

namespace Vnti.IntegrationTests;

/// <summary>
/// One disposable PostgreSQL server with one database per store: home, vault and two synthetic nodes
/// (JM, TT), each migrated with the runner behind Vnti.Admin migrate. Synthetic data only.
/// </summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:17-alpine")
        // Several pilot stacks (two home services with a home and a vault store each, two nodes, all pooled) share this
        // server when test classes run in parallel (ADR-031 doubled the traveller-side databases). Each stack also keeps
        // its own pools, so the test connection strings below cap and prune them; the server limit is the safety margin.
        .WithCommand("-c", "max_connections=2000")
        .Build();

    public string Home { get; private set; } = string.Empty;
    public string Vault { get; private set; } = string.Empty;
    public string NodeSa { get; private set; } = string.Empty;
    public string NodeAe { get; private set; } = string.Empty;

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();
        Home = await CreateAndMigrateAsync("vnti_home", StoreKind.Home, null);
        Vault = await CreateAndMigrateAsync("vnti_vault", StoreKind.Vault, null);
        NodeSa = await CreateAndMigrateAsync("vnti_node_jm", StoreKind.Node, CountryCode.Parse("JM"));
        NodeAe = await CreateAndMigrateAsync("vnti_node_tt", StoreKind.Node, CountryCode.Parse("TT"));
    }

    /// <summary>A fresh, migrated node database for tests that must not share an audit chain.</summary>
    public Task<string> CreateNodeDatabaseAsync(string country) =>
        CreateAndMigrateAsync($"vnti_node_{country.ToLowerInvariant()}_{Guid.NewGuid():N}", StoreKind.Node, CountryCode.Parse(country));

    public async Task<string> CreateEmptyDatabaseAsync(string name)
    {
        await using var connection = new NpgsqlConnection(_container.GetConnectionString());
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand($"CREATE DATABASE {name}", connection);
        await command.ExecuteNonQueryAsync();
        // Capped, quickly pruned pools: a finished test's stack must give its connections back before the next ones open
        // (CI runners hit "53300: too many clients" with Npgsql's defaults of 100 per pool and 300 s idle lifetime).
        return new NpgsqlConnectionStringBuilder(_container.GetConnectionString())
        {
            Database = name,
            MaxPoolSize = 20,
            ConnectionIdleLifetime = 10,
            ConnectionPruningInterval = 5,
        }.ConnectionString;
    }

    public async Task<string> CreateAndMigrateAsync(string name, StoreKind store, CountryCode? country)
    {
        var connectionString = await CreateEmptyDatabaseAsync(name);
        await new SqlMigrator(store, connectionString, country).MigrateAsync();
        return connectionString;
    }

    public async ValueTask DisposeAsync() => await _container.DisposeAsync();
}
