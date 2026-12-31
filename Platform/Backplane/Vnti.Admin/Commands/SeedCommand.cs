using Npgsql;
using Vnti.Infra.Services.Seeding;

namespace Vnti.Admin.Commands;

/// <summary>
/// <c>vnti-admin seed status [country]</c> (ADR-050, after AMAN's seed file list): the seed files in Data/Seeds with their
/// checksum and, when <c>VNTI_MIGRATOR_CONNECTION</c> points at a node database, whether each part is pending, applied or
/// changed since it was applied. Nodes apply the files themselves at start, through their own services, so every
/// product still goes through validation, publication and dual control.
/// </summary>
public static class SeedCommand
{
    private static readonly string[] Parts = ["risk", "lookups", "blocks", "sample", "pack", "products"];

    public static async Task<int> RunAsync(string[] args)
    {
        if (args.Length is < 1 or > 2 || args[0] != "status")
        {
            await Console.Error.WriteLineAsync("Usage: Vnti.Admin seed status [country-code]");
            return 2;
        }

        var folder = SeedFiles.Folder;
        var country = args.Length == 2 ? args[1].ToUpperInvariant() : null;
        var files = SeedFiles.Types.SelectMany(type => SeedFiles.List(folder, type)).Where(f => country is null || string.Equals(f.Name, country, StringComparison.OrdinalIgnoreCase)).ToList();
        var history = await HistoryAsync();
        foreach (var file in files)
        {
            var checksum = SeedFiles.Checksum(file.Path);
            var parts = history is null
                ? "database not checked"
                : string.Join(", ", (file.Type == SeedFiles.Lookups ? ["lookups"] : Parts).Select(part => $"{part} {StatusOf(history, file.FileName, part, checksum)}"));
            Console.WriteLine($"{file.FileName}  {checksum[..12]}  {parts}");
        }

        foreach (var bad in SeedFiles.BadlyNamed(folder))
        {
            Console.WriteLine($"{bad}  not applied: name must be <name>-<yyyyMMddHHmm>.<Type>.json with a known type");
        }

        return 0;
    }

    private static string StatusOf(Dictionary<(string File, string Part), string> history, string file, string part, string checksum) =>
        !history.TryGetValue((file, part), out var applied) ? "pending" : applied == checksum ? "applied" : "changed since applied";

    private static async Task<Dictionary<(string File, string Part), string>?> HistoryAsync()
    {
        var connectionString = Environment.GetEnvironmentVariable("VNTI_MIGRATOR_CONNECTION");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return null;
        }

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT file_name, part, checksum FROM seed_history", connection);
        await using var reader = await command.ExecuteReaderAsync();
        var history = new Dictionary<(string, string), string>();
        while (await reader.ReadAsync())
        {
            history[(reader.GetString(0), reader.GetString(1))] = reader.GetString(2);
        }

        return history;
    }
}
