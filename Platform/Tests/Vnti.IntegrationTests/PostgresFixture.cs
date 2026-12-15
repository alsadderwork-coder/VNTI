using Npgsql;
using Testcontainers.PostgreSql;
using Vnti.Core.Domain.Shared;
using Vnti.Infra.Persistence;

[assembly: AssemblyFixture(typeof(Vnti.IntegrationTests.PostgresFixture))]

namespace Vnti.IntegrationTests;

/// <summary>
/// One disposable PostgreSQL server with one database per store: hub, vault and two synthetic nodes
/// (SA, AE), each migrated with Vnti.Migrator's runner. Synthetic data only.
/// </summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:17-alpine")
        // Several pilot stacks (two home services with a hub and a vault store each, two nodes, all pooled) share this
        // server when test classes run in parallel (ADR-031 doubled the traveller-side databases).
        .WithCommand("-c", "max_connections=1000")
        .Build();

    public string Hub { get; private set; } = string.Empty;
    public string Vault { get; private set; } = string.Empty;
    public string NodeSa { get; private set; } = string.Empty;
    public string NodeAe { get; private set; } = string.Empty;

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();
        Hub = await CreateAndMigrateAsync("vnti_hub", StoreKind.Hub, null);
        Vault = await CreateAndMigrateAsync("vnti_vault", StoreKind.Vault, null);
        NodeSa = await CreateAndMigrateAsync("vnti_node_sa", StoreKind.Node, CountryCode.Parse("SA"));
        NodeAe = await CreateAndMigrateAsync("vnti_node_ae", StoreKind.Node, CountryCode.Parse("AE"));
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
        return new NpgsqlConnectionStringBuilder(_container.GetConnectionString()) { Database = name }.ConnectionString;
    }

    public async Task<string> CreateAndMigrateAsync(string name, StoreKind store, CountryCode? country)
    {
        var connectionString = await CreateEmptyDatabaseAsync(name);
        await new SqlMigrator(store, connectionString, country).MigrateAsync();
        return connectionString;
    }

    public async ValueTask DisposeAsync() => await _container.DisposeAsync();
}
