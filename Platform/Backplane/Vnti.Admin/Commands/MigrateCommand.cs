using Vnti.Core.Domain.Shared;
using Vnti.Infra.Persistence;

namespace Vnti.Admin.Commands;

/// <summary><c>vnti-admin migrate &lt;home|vault|node&gt; [country]</c>: one store per invocation (ADR-010), formerly Vnti.Migrator.</summary>
public static class MigrateCommand
{
    public static async Task<int> RunAsync(string[] args)
    {
        // Runs the migrations of one store per invocation (ADR-010), in a pipeline step or Kubernetes Job.
        // Usage: Vnti.Admin migrate <home|vault|node> [country-code]
        // The connection string comes from the VNTI_MIGRATOR_CONNECTION environment variable, never from arguments.
        if (args.Length is < 1 or > 2 || !Enum.TryParse<StoreKind>(args[0], ignoreCase: true, out var store))
        {
            await Console.Error.WriteLineAsync("Usage: Vnti.Admin migrate <home|vault|node> [country-code]");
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

        var applied = await new SqlMigrator(store, connectionString, country).MigrateAsync();
        Console.WriteLine(applied.Count == 0
            ? $"{store}: up to date."
            : $"{store}: applied {string.Join(", ", applied)}.");
        return 0;
    }
}
