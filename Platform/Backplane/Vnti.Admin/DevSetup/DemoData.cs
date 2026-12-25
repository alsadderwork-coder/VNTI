using System.Text;
using System.Text.Json;

namespace Vnti.Admin.DevSetup;

/// <summary>
/// Demo data and sign-in page test users for the local stack (ADR-029). Runs on every start, also when the secrets
/// already exist, so a stack created before this feature gets it without regenerating keys. Each portal reads only its
/// own file, and only outside production unless VNTI_ALLOW_TEST_USERS is set (the compose stack sets it; Helm does not).
/// </summary>
public static class DemoData
{
    public const int Travellers = 12;

    /// <summary>
    /// The demo travellers' nationalities, in the order of the simulators' DemoSeeder people list (an integration test
    /// keeps the two equal). Only the home each one belongs to is derived from it.
    /// </summary>
    public static readonly IReadOnlyList<string> TravellerNationalities = ["JAM", "EGY", "IND", "PAK", "PHL", "JOR", "NGA", "TTO", "KEN", "SYR", "IDN", "TUR"];

    /// <summary>
    /// The home service of demo traveller <paramref name="index"/>: a national of a member in the stack belongs to that
    /// member's home (ADR-031); everyone else takes the countries in turn. Same rule as the simulators' DemoSeedOptions.HomeOf.
    /// </summary>
    public static string HomeOf(int index, IReadOnlyList<string> countries)
    {
        var nationality = TravellerNationalities[(index - 1) % TravellerNationalities.Count];
        var own = DemoCountries.All.FirstOrDefault(c => c.Nationality == nationality)?.Code;
        return own is not null && countries.Contains(own, StringComparer.OrdinalIgnoreCase) ? own : countries[(index - 1) % countries.Count];
    }

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public static void Write(string directory)
    {
        var simulatorsEnv = Path.Combine(directory, "simulators.env");
        if (!File.Exists(simulatorsEnv))
        {
            return;
        }

        foreach (var nodeEnv in Directory.GetFiles(directory, "node-*.env"))
        {
            var country = Path.GetFileNameWithoutExtension(nodeEnv)["node-".Length..];
            WriteUsers(Path.Combine(directory, $"test-users-{country}.json"), StaffAccounts(ReadEnv(nodeEnv)));
        }

        foreach (var homeEnv in Directory.GetFiles(directory, "home-*.env"))
        {
            var country = Path.GetFileNameWithoutExtension(homeEnv)["home-".Length..];
            WriteUsers(Path.Combine(directory, $"test-users-home-{country}.json"), StaffAccounts(ReadEnv(homeEnv)));
        }

        // ADR-073: the operator portal's demo staff.
        var operatorEnv = Path.Combine(directory, OperatorFiles.EnvFile);
        if (File.Exists(operatorEnv))
        {
            WriteUsers(Path.Combine(directory, "test-users-operator.json"), StaffAccounts(ReadEnv(operatorEnv), "Operator__Accounts"));
        }

        var simulators = ReadEnv(simulatorsEnv);
        if (!simulators.TryGetValue("Simulator__Seed__TravellerPassword", out var travellerPassword))
        {
            travellerPassword = DevSecrets.TravellerPassword();
            var lines = new StringBuilder()
                .AppendLine("Simulator__Seed__Enabled=true")
                .AppendLine($"Simulator__Seed__Travellers={Travellers}")
                .AppendLine($"Simulator__Seed__TravellerPassword={travellerPassword}");

            // The JM officer decides some seeded cases, so the queue, decisions and the traveller's card have content.
            var jmEnv = Path.Combine(directory, "node-jm.env");
            if (File.Exists(jmEnv) && StaffAccounts(ReadEnv(jmEnv)).FirstOrDefault(a => a.Role == "officer") is { } officer)
            {
                lines.AppendLine($"Simulator__Seed__Officers__JM__Email={officer.Email}")
                    .AppendLine($"Simulator__Seed__Officers__JM__Password={officer.Password}");
            }

            var existing = File.ReadAllText(simulatorsEnv);
            File.WriteAllText(simulatorsEnv, (existing.EndsWith('\n') || existing.Length == 0 ? existing : existing + "\n") + lines);
        }

        // ADR-031: each demo traveller belongs to one home service; the simulators use the same rule (DemoSeedOptions.HomeOf).
        var countries = (simulators.GetValueOrDefault("Simulator__Seed__Countries") ?? string.Join(',', DemoCountries.DefaultCodes)).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        for (var c = 0; c < countries.Length; c++)
        {
            var travellers = Enumerable.Range(1, Travellers)
                .Where(i => string.Equals(HomeOf(i, countries), countries[c], StringComparison.OrdinalIgnoreCase))
                .Select(i => new TestUser($"Demo traveller {i:D2}", $"demo{i:D2}@travellers.vnti.test", travellerPassword, "traveller"))
                .ToList();
            WriteUsers(Path.Combine(directory, $"test-users-traveller-{countries[c].ToLowerInvariant()}.json"), travellers);
        }

        var credentials = Path.Combine(directory, "credentials.txt");
        if (File.Exists(credentials) && !File.ReadAllText(credentials).Contains("Demo travellers", StringComparison.Ordinal))
        {
            File.AppendAllText(credentials, $"{Environment.NewLine}Demo travellers (created by the simulators at start-up with VNTI_DEMO_TRAVELLERS=true, or from the simulators' /seed page): demo01@travellers.vnti.test to demo{Travellers:D2}@travellers.vnti.test / {travellerPassword}; each signs in at the traveller portal of the home service it belongs to (nationals of a member at their own country's).{Environment.NewLine}Each sign-in page lists its own accounts (development only).{Environment.NewLine}");
        }
    }

    private static List<TestUser> StaffAccounts(Dictionary<string, string> env, string prefix = "Seed__Accounts")
    {
        var accounts = new List<TestUser>();
        for (var i = 0; env.TryGetValue($"{prefix}__{i}__Email", out var email); i++)
        {
            accounts.Add(new TestUser(
                env.GetValueOrDefault($"{prefix}__{i}__DisplayName") ?? email,
                email,
                env.GetValueOrDefault($"{prefix}__{i}__Password") ?? string.Empty,
                env.GetValueOrDefault($"{prefix}__{i}__Role") ?? string.Empty));
        }

        return accounts;
    }

    internal static Dictionary<string, string> ReadEnv(string path) =>
        File.ReadAllLines(path)
            .Where(l => l.Length > 0 && !l.StartsWith('#') && l.Contains('='))
            .Select(l => (Key: l[..l.IndexOf('=')], Value: l[(l.IndexOf('=') + 1)..]))
            .GroupBy(p => p.Key)
            .ToDictionary(g => g.Key, g => g.Last().Value);

    private static void WriteUsers(string path, List<TestUser> users) => File.WriteAllText(path, JsonSerializer.Serialize(users, Json));

    private sealed record TestUser(string Name, string Email, string Password, string Role);
}
