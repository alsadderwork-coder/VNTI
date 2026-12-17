using Vnti.Admin.DevSetup;

namespace Vnti.UnitTests.DevSetup;

/// <summary>ADR-047: a local stack from before the country grants gets their files and settings without new keys.</summary>
public sealed class CountryGrantFilesTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("vnti-grants-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string Node(string country) => Path.Combine(_folder, $"node-{country}.env");

    [Fact]
    public void Existing_secrets_are_topped_up_once()
    {
        foreach (var country in new[] { "jm", "tt" })
        {
            File.WriteAllText(Node(country), $"Deployment__CountryCode={country.ToUpperInvariant()}\nSeed__Accounts__3__Email=admin@{country}.vnti.test\nSeed__Accounts__3__Password=synthetic-{country}\r\nLast=line without an end");
        }

        Assert.True(CountryGrantFiles.AddMissing(_folder));
        var lines = File.ReadAllLines(Node("jm"));
        Assert.Contains("Last=line without an end", lines);
        Assert.Contains("Seed__CountryGrantsPath=/secrets/country-grants-jm.json", lines);
        Assert.Contains("Seed__Accounts__4__Email=admin2@jm.vnti.test", lines);
        Assert.Contains("Seed__Accounts__4__Password=synthetic-jm", lines);
        Assert.Contains(lines, l => l.StartsWith("Federation__Peers__node-TT=", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, l => l.StartsWith("Federation__Peers__node-JM=", StringComparison.Ordinal));
        Assert.True(File.Exists(Path.Combine(_folder, "country-grants-tt.json")));

        var before = Directory.GetFiles(_folder).ToDictionary(f => f, File.ReadAllText);
        Assert.False(CountryGrantFiles.AddMissing(_folder));
        Assert.All(before, f => Assert.Equal(f.Value, File.ReadAllText(f.Key)));
    }

    [Fact]
    public void A_countrys_file_holds_only_what_it_gave_and_received()
    {
        CountryGrantFiles.Write(_folder, ["JM", "TT", "BB"]);
        var jamaica = File.ReadAllText(Path.Combine(_folder, "country-grants-jm.json"));
        Assert.Contains("ic-jm-demo-tt", jamaica, StringComparison.Ordinal);
        Assert.Contains("ic-bb-demo-jm", jamaica, StringComparison.Ordinal);
        Assert.DoesNotContain("ic-tt-demo-bb", jamaica, StringComparison.Ordinal);
    }
}
