using System.Text.Json;
using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Messaging;

namespace Vnti.UnitTests.Catalogue;

/// <summary>FR-PAY-014: an expedited tier has its own fee line and decision target, shorter than the standard one.</summary>
public sealed class ProcessingTargetTests
{
    private static ProductDefinition Seed(string country)
    {
        using var file = JsonDocument.Parse(File.ReadAllText(TestSeeds.Pack(country)));
        var seed = ProductDefinition.Parse(file.RootElement.GetProperty("definition").GetRawText());
        return country == "JM" ? TestSeeds.Paid(seed) : seed;
    }

    [Theory]
    [InlineData("TT")]
    [InlineData("JM")]
    public void Seed_products_are_valid(string country) => TestSeeds.AssertValidButForApplicationFees(Seed(country));

    [Fact]
    public void Expedite_needs_a_target_that_is_shorter_than_standard()
    {
        var jm = Seed("JM");
        Assert.Contains((jm with { Targets = null }).Validate(), p => p.Contains("expeditedHours", StringComparison.Ordinal));
        Assert.Contains((jm with { Targets = new ProcessingTargets(24, 48) }).Validate(), p => p.Contains("shorter", StringComparison.Ordinal));
        Assert.Contains((jm with { Targets = new ProcessingTargets(0, null) }).Validate(), p => p.Contains("between", StringComparison.Ordinal));
        Assert.Contains((jm with { Fees = [.. jm.Fees.Where(f => f.AppliesWhen != FeeConditions.Expedited)] }).Validate(), p => p.Contains("fee line", StringComparison.Ordinal));
        Assert.Equal(24, jm.Targets!.For(expedited: true));
        Assert.Equal(120, jm.Targets.For(expedited: false));
    }
}
