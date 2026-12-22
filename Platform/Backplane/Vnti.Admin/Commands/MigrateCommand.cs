using System.Text.RegularExpressions;
using Npgsql;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Enums;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;

namespace Vnti.Admin.Commands;

/// <summary>
/// <c>vnti-admin migrate &lt;home|vault|node&gt; [country] [--create-database]</c>: one store per invocation (ADR-010),
/// formerly Vnti.Migrator. <c>--create-database</c> (local stack only) first creates the store's database when it is
/// missing, so a stack upgraded on an older PostgreSQL volume still starts; deployments get their databases from the DBA.
/// </summary>
public static partial class MigrateCommand
{
    public const string CreateDatabaseFlag = "--create-database";
    public static async Task<int> RunAsync(string[] args)
    {
        // Runs the migrations of one store per invocation (ADR-010), in a pipeline step or Kubernetes Job.
        // Usage: Vnti.Admin migrate <home|vault|node|operator> [country-code] [--create-database]
        // The connection string comes from the VNTI_MIGRATOR_CONNECTION environment variable, never from arguments.
        var createDatabase = args.Contains(CreateDatabaseFlag, StringComparer.Ordinal);
        args = [.. args.Where(a => a != CreateDatabaseFlag)];
        if (args.Length is < 1 or > 2 || !Enum.TryParse<StoreKind>(args[0], ignoreCase: true, out var store))
        {
            await Console.Error.WriteLineAsync("Usage: Vnti.Admin migrate <home|vault|node|operator> [country-code]");
            return 2;
        }

        var connectionString = Environment.GetEnvironmentVariable("VNTI_MIGRATOR_CONNECTION");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            await Console.Error.WriteLineAsync("VNTI_MIGRATOR_CONNECTION is not set.");
            return 2;
        }

        CountryCode? country = null;
        if (store == StoreKind.Node)
        {
            if (args.Length != 2 || !CountryCode.TryParse(args[1], out var parsed))
            {
                await Console.Error.WriteLineAsync("A node store needs an ISO 3166-1 alpha-2 country code.");
                return 2;
            }

            country = parsed;
        }

        if (createDatabase)
        {
            await EnsureDatabaseAsync(connectionString);
        }

        var applied = await new SqlMigrator(store, connectionString, country).MigrateAsync();
        Console.WriteLine(applied.Count == 0
            ? $"{store}: up to date."
            : $"{store}: applied {string.Join(", ", applied)}.");
        return 0;
    }

    /// <summary>Creates the connection's database when it does not exist, connecting to the maintenance database.</summary>
    public static async Task<bool> EnsureDatabaseAsync(string connectionString)
    {
        var target = new NpgsqlConnectionStringBuilder(connectionString);
        var name = target.Database ?? throw new InvalidOperationException("The connection string names no database.");
        if (!DatabaseName().IsMatch(name))
        {
            throw new InvalidOperationException($"Refusing to create database '{name}': only lower-case letters, digits and underscores.");
        }

        var maintenance = new NpgsqlConnectionStringBuilder(connectionString) { Database = "postgres", Pooling = false };
        await using var connection = new NpgsqlConnection(maintenance.ConnectionString);
        await connection.OpenAsync();
        await using (var exists = new NpgsqlCommand("SELECT 1 FROM pg_database WHERE datname = @name", connection))
        {
            exists.Parameters.AddWithValue("name", name);
            if (await exists.ExecuteScalarAsync() is not null)
            {
                return false;
            }
        }

        // CREATE DATABASE takes no parameters; the name is validated above and quoted.
        await using (var create = new NpgsqlCommand($"CREATE DATABASE \"{name}\"", connection))
        {
            await create.ExecuteNonQueryAsync();
        }

        Console.WriteLine($"created database {name}.");
        return true;
    }

    [GeneratedRegex("^[a-z][a-z0-9_]{0,62}$")]
    private static partial Regex DatabaseName();
}
