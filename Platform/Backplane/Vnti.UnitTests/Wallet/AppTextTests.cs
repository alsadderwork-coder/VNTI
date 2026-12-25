using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Vnti.Wallet.Core.Texts;

namespace Vnti.UnitTests.Wallet;

/// <summary>The app says what the portal says, in both languages (ADR-079).</summary>
public partial class AppTextTests
{
    private static readonly TextCatalogue English = TextCatalogue.For("en");
    private static readonly TextCatalogue Arabic = TextCatalogue.For("ar-JO");

    [Fact]
    public void Both_languages_have_the_same_texts() =>
        Assert.Equal(English.Keys.Order(StringComparer.Ordinal), Arabic.Keys.Order(StringComparer.Ordinal));

    [Fact]
    public void A_translation_has_the_same_placeholders() =>
        // Arabic writes "one" and "two" as words.
        Assert.All(English.Keys.Where(k => !k.EndsWith(".one", StringComparison.Ordinal) && !k.EndsWith(".two", StringComparison.Ordinal)), key => Assert.Equal(Placeholders(English.T(key)), Placeholders(Arabic.T(key))));

    [Fact]
    public void Every_text_the_app_asks_for_exists()
    {
        var known = English.Keys.ToHashSet();
        var prefixes = known.Select(k => k.Split('.')[0]).ToHashSet();
        var sources = Directory.EnumerateFiles(MobileFolder(), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Split(Path.DirectorySeparatorChar).Any(p => p is "obj" or "bin"))
            .Select(File.ReadAllText)
            .ToList();
        Assert.NotEmpty(sources);
        var counted = sources.SelectMany(s => CountedKey().Matches(s)).Select(m => m.Groups[1].Value).ToHashSet();
        var asked = sources.SelectMany(s => Key().Matches(s)).Select(m => m.Groups[1].Value)
            .Where(k => prefixes.Contains(k.Split('.')[0]) && !FileName().IsMatch(k))
            .ToHashSet();
        Assert.All(asked.Except(counted), k => Assert.Contains(k, known));
        Assert.All(counted, k => Assert.True(known.Contains($"{k}.one") && known.Contains($"{k}.other"), k));
    }

    [Theory]
    [InlineData(1, "one")]
    [InlineData(2, "two")]
    [InlineData(5, "few")]
    [InlineData(11, "other")]
    [InlineData(103, "few")]
    public void Arabic_counts_with_its_own_forms(int count, string form) =>
        Assert.Equal(Arabic.T($"svc.documentsCount.{form}", ("count", count)), Arabic.N("svc.documentsCount", count));

    [Fact]
    public void An_unknown_language_reads_English_and_an_unknown_status_is_split_into_words()
    {
        Assert.Equal("en", TextCatalogue.For("fr").Language);
        Assert.Equal("Some New State", English.Status("SomeNewState"));
    }

    [Fact]
    public void Every_country_has_its_codes()
    {
        Assert.Equal(TextCatalogue.World.Count, TextCatalogue.World.Select(c => c.Alpha3).Distinct().Count());
        Assert.All(TextCatalogue.World, c => Assert.True(c.Alpha3.Length == 3 && c.Alpha2.Length == 2));
        Assert.Contains(TextCatalogue.World, c => c is { Alpha3: "JOR", Alpha2: "JO", CallingCode: "962" });
    }

    private static string[] Placeholders(string text) => [.. Placeholder().Matches(text).Select(m => m.Value).Distinct().Order(StringComparer.Ordinal)];

    private static string MobileFolder([CallerFilePath] string file = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file)!, "..", "..", "..", "Mobile"));

    [GeneratedRegex("\"([a-z][A-Za-z]*(?:\\.[A-Za-z0-9-]+)+)\"")]
    private static partial Regex Key();

    [GeneratedRegex("\\bN\\(\"([A-Za-z.]+)\"")]
    private static partial Regex CountedKey();

    [GeneratedRegex("\\{[a-zA-Z]+\\}")]
    private static partial Regex Placeholder();

    [GeneratedRegex("\\.(json|png|svg|jpg|pdf|cs)$")]
    private static partial Regex FileName();
}
