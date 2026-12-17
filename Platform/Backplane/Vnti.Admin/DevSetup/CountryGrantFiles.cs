using System.Text.Json;
using Vnti.Infra.Security;

namespace Vnti.Admin.DevSetup;

/// <summary>
/// The demo credentials the countries of a local stack gave each other (ADR-047): for every ordered pair a client id, a
/// secret and a TOTP key. Each country's file holds only the credentials it gave and the ones it received. Synthetic.
/// </summary>
public static class CountryGrantFiles
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private const string AdministratorPassword = "Seed__Accounts__3__Password=";

    private sealed record Credential(string Country, string ClientId, string ClientSecret, string TotpKey);

    public static string FileName(string country) => $"country-grants-{country.ToLowerInvariant()}.json";

    /// <summary>Writes one file per country and returns their paths by country code.</summary>
    public static IReadOnlyDictionary<string, string> Write(string directory, IReadOnlyList<string> countries)
    {
        var codes = countries.Select(c => c.ToUpperInvariant()).ToList();
        var pairs = codes.SelectMany(from => codes.Where(to => to != from), (from, to) => (From: from, To: to, ClientId: $"ic-{from.ToLowerInvariant()}-demo-{to.ToLowerInvariant()}", Secret: DevSecrets.Secret(32), Key: Totp.NewKey())).ToList();
        var paths = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var country in codes)
        {
            paths[country] = Path.Combine(directory, FileName(country));
            File.WriteAllText(paths[country], JsonSerializer.Serialize(new
            {
                given = pairs.Where(p => p.From == country).Select(p => new Credential(p.To, p.ClientId, p.Secret, p.Key)),
                received = pairs.Where(p => p.To == country).Select(p => new Credential(p.From, p.ClientId, p.Secret, p.Key)),
            }, Json));
        }

        return paths;
    }

    /// <summary>The node settings that go with the files: where this country's file is, and the other nodes' addresses for tokens.</summary>
    public static IEnumerable<(string Key, string Value)> Settings(string country, IEnumerable<string> countries) =>
        countries.Select(c => c.ToUpperInvariant()).Where(c => !string.Equals(c, country, StringComparison.OrdinalIgnoreCase))
            .Select(c => ($"Federation__Peers__node-{c}", DevSecrets.ComposeIntegrationUrl("node", c)))
            .Prepend(("Seed__CountryGrantsPath", $"{EnvFiles.ContainerSecretsDirectory}/{FileName(country)}"));

    /// <summary>A second country administrator: the first one creates a grant, and somebody else has to approve it.</summary>
    public static IEnumerable<(string Key, string Value)> SecondAdministrator(string country, string password) =>
    [
        ("Seed__Accounts__4__Email", $"admin2@{country.ToLowerInvariant()}.vnti.test"),
        ("Seed__Accounts__4__Password", password),
        ("Seed__Accounts__4__Role", "country-admin"),
        ("Seed__Accounts__4__DisplayName", $"Second country administrator {country.ToUpperInvariant()}"),
    ];

    /// <summary>Adds the files and settings to secrets generated before ADR-047. Returns false when they are already there.</summary>
    public static bool AddMissing(string directory)
    {
        var envFiles = Directory.GetFiles(directory, "node-??.env").ToDictionary(f => Path.GetFileNameWithoutExtension(f)["node-".Length..].ToUpperInvariant(), f => f);
        if (envFiles.Count == 0)
        {
            return false;
        }

        var changed = false;
        if (envFiles.Keys.Any(c => !File.Exists(Path.Combine(directory, FileName(c)))))
        {
            Write(directory, [.. envFiles.Keys]);
            changed = true;
        }

        foreach (var (country, path) in envFiles)
        {
            var text = File.ReadAllText(path);
            var password = text.Split('\n').FirstOrDefault(l => l.StartsWith(AdministratorPassword, StringComparison.Ordinal))?[AdministratorPassword.Length..].Trim();
            var administrator = password is { Length: > 0 } ? SecondAdministrator(country, password) : [];
            var missing = administrator.Concat(Settings(country, envFiles.Keys)).Where(s => !text.Contains($"{s.Key}=", StringComparison.Ordinal)).Select(s => $"{s.Key}={s.Value}").ToList();
            if (missing.Count > 0)
            {
                File.AppendAllText(path, (text.EndsWith('\n') ? string.Empty : Environment.NewLine) + string.Join(Environment.NewLine, missing) + Environment.NewLine);
                changed = true;
            }
        }

        return changed;
    }
}
