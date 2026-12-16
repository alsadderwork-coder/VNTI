using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Npgsql;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Enums;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;

namespace Vnti.Infra.NHibernate;

/// <summary>
/// Applies the versioned SQL scripts of one store (ADR-010). Scripts are embedded resources under
/// Migrations/{Home|Vault|Node}, applied in file-name order, each in its own transaction, recorded in
/// schema_migrations with a checksum. A changed script that was already applied stops the run.
/// A session-level advisory lock prevents two migrators running against one database.
/// Node scripts receive the node's country code through the {{country_code}} placeholder.
/// </summary>
public sealed class SqlMigrator(StoreKind store, string connectionString, CountryCode? nodeCountry = null)
{
    private const long AdvisoryLockKey = 0x564E5449_4D494752; // "VNTIMIGR"
    private const string CountryPlaceholder = "{{country_code}}";

    public sealed record Script(string Version, string Sql, string Checksum);

    public static IReadOnlyList<Script> LoadScripts(StoreKind store)
    {
        var assembly = typeof(SqlMigrator).Assembly;
        var prefix = $"{assembly.GetName().Name}.Migrations.{store}.";
        return assembly.GetManifestResourceNames()
            .Where(name => name.StartsWith(prefix, StringComparison.Ordinal) && name.EndsWith(".sql", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .Select(name =>
            {
                var sql = ReadResource(assembly, name);
                var version = name[prefix.Length..^".sql".Length];
                var checksum = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(sql)));
                return new Script(version, sql, checksum);
            })
            .ToList();
    }

    public async Task<IReadOnlyList<string>> MigrateAsync(CancellationToken cancellationToken = default)
    {
        if (store == StoreKind.Node && nodeCountry is null)
        {
            throw new InvalidOperationException("A node store needs its country code.");
        }

        var applied = new List<string>();
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await ExecuteAsync(connection, null, $"SELECT pg_advisory_lock({AdvisoryLockKey})", cancellationToken);
        try
        {
            await ExecuteAsync(connection, null, """
                CREATE TABLE IF NOT EXISTS schema_migrations (
                    version text PRIMARY KEY,
                    checksum text NOT NULL,
                    applied_at timestamptz NOT NULL DEFAULT now()
                )
                """, cancellationToken);

            var existing = await ReadAppliedAsync(connection, cancellationToken);
            foreach (var script in LoadScripts(store))
            {
                if (existing.TryGetValue(script.Version, out var checksum))
                {
                    if (checksum != script.Checksum)
                    {
                        throw new InvalidOperationException(
                            $"Migration {script.Version} of the {store} store changed after it was applied. Add a new script instead.");
                    }

                    continue;
                }

                await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
                await ExecuteAsync(connection, transaction, Render(script.Sql), cancellationToken);
                await using (var record = new NpgsqlCommand(
                    "INSERT INTO schema_migrations (version, checksum) VALUES (@version, @checksum)", connection, transaction))
                {
                    record.Parameters.AddWithValue("version", script.Version);
                    record.Parameters.AddWithValue("checksum", script.Checksum);
                    await record.ExecuteNonQueryAsync(cancellationToken);
                }

                await transaction.CommitAsync(cancellationToken);
                applied.Add(script.Version);
            }
        }
        finally
        {
            await ExecuteAsync(connection, null, $"SELECT pg_advisory_unlock({AdvisoryLockKey})", CancellationToken.None);
        }

        return applied;
    }

    private string Render(string sql)
    {
        if (store != StoreKind.Node)
        {
            return sql;
        }

        // CountryCode only holds two ASCII letters, so the substitution cannot inject SQL.
        return sql.Replace(CountryPlaceholder, nodeCountry!.Value.Value, StringComparison.Ordinal);
    }

    private static async Task<Dictionary<string, string>> ReadAppliedAsync(NpgsqlConnection connection, CancellationToken cancellationToken)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        await using var command = new NpgsqlCommand("SELECT version, checksum FROM schema_migrations", connection);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            result[reader.GetString(0)] = reader.GetString(1);
        }

        return result;
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction, string sql, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static string ReadResource(Assembly assembly, string name)
    {
        using var stream = assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Missing migration resource {name}.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }
}
