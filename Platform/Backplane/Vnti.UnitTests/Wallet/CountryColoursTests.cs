using System.Runtime.CompilerServices;
using System.Text.Json;
using Vnti.Wallet.Core.Texts;

namespace Vnti.UnitTests.Wallet;

/// <summary>A country looks the same in the app as in its portal (ADR-077).</summary>
public class CountryColoursTests
{
    [Fact]
    public void The_app_works_out_the_same_colours_as_the_portal()
    {
        var samples = JsonSerializer.Deserialize<List<Sample>>(File.ReadAllText(Path.Combine(Folder(), "portal-colours.json")), JsonSerializerOptions.Web)!;
        Assert.True(samples.Count > 40);
        Assert.All(samples, s =>
        {
            var css = s.Style.Split(';').Select(v => v.Split(':', 2)).ToDictionary(v => v[0], v => v[1]);
            var look = CountryColours.Of(new ChosenColours(s.Primary, s.Accent, s.Sidebar), s.Country);
            Assert.Equal(new ThemeColours(css["--primary"], css["--primary-foreground"], css["--sidebar-primary"], css["--sidebar-accent"], css["--sidebar-accent-foreground"], css["--aurora-a"]), look.For(s.Theme == "dark"));
            Assert.Equal(css["--flag-ribbon"].Count(c => c == ','), look.Stripes.Count);
            Assert.All(look.Stripes, stripe => Assert.Contains(stripe, css["--flag-ribbon"], StringComparison.Ordinal));
        });
    }

    [Theory]
    [InlineData("red")]
    [InlineData("#12345")]
    [InlineData("#1234567")]
    [InlineData("")]
    public void A_colour_that_is_none_is_left_out(string colour) =>
        Assert.Equal(CountryColours.Of(null, "JM"), CountryColours.Of(new ChosenColours(colour, colour, colour), "jm"));

    private static string Folder([CallerFilePath] string file = "") => Path.GetDirectoryName(file)!;

    private sealed record Sample(string Country, string Theme, string Style, string? Primary = null, string? Accent = null, string? Sidebar = null);
}
