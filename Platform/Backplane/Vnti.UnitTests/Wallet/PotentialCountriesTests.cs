using System.Text.Json;
using Vnti.Wallet.Core.Research;

namespace Vnti.UnitTests.Wallet;

/// <summary>The research page of the app reads the portal's data file.</summary>
public class PotentialCountriesTests
{
    private static readonly PotentialCountries Data = PotentialCountries.BuiltIn();

    [Fact]
    public void The_data_file_is_complete()
    {
        Assert.NotEmpty(Data.Agreements);
        Assert.NotNull(Data.Pricing);
        Assert.Contains(Data.Benchmark.Programmes, p => p.IsVnti);
        Assert.All(Data.Countries, c =>
        {
            Assert.Contains(c.ResearchGroup, Data.Meta.ResearchGroups);
            Assert.Contains(c.Tier, Data.Tiers);
            Assert.InRange(c.Score.Total, 0, Data.HighestScore);
        });
        Assert.Equal(Data.Countries.Max(c => c.Score.Total), Data.Ranked[0].Score.Total);
    }

    [Fact]
    public void A_published_data_set_takes_its_place_and_a_broken_one_does_not()
    {
        using var published = JsonDocument.Parse(JsonSerializer.Serialize(Data with { Countries = [Data.Countries[0]] }, JsonSerializerOptions.Web));
        using var broken = JsonDocument.Parse("""{ "countries": [ { "name": "Synthetic" } ], "meta": {} }""");
        Assert.Single(PotentialCountries.From(published.RootElement).Countries);
        Assert.Equal(Data.Countries.Count, PotentialCountries.From(broken.RootElement).Countries.Count);
        Assert.Equal(Data.Countries.Count, PotentialCountries.From(null).Countries.Count);
    }

    [Fact]
    public void Research_text_keeps_its_links_and_loses_other_marks() =>
        Assert.Equal(
            [new("See "), new("the law", "https://example.test/a"), new(", now in force.")],
            PotentialCountries.Parts("See [the **law**](https://example.test/a), *now* in force."));

    [Theory]
    [InlineData("USD 24", 24.0)]
    [InlineData("US USD 1,014.50 (example)", 1014.50)]
    [InlineData("Free of charge", 0.0)]
    [InlineData("INR 200", null)]
    public void A_yearly_cost_is_compared_only_when_it_is_stated(string text, double? usd) =>
        Assert.Equal((decimal?)usd, new BenchmarkFee("Synthetic", text, 1, text, null, "H").PerYearUsd);
}
