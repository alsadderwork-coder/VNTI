using System.Text.Json;
using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Messaging;

namespace Vnti.UnitTests.Catalogue;

/// <summary>FR-PAY-014: an expedited tier has its own fee line and decision target, shorter than the standard one.</summary>
public sealed class ProcessingTargetTests
{
    private static ProductDefinition Seed(string country)
    {
        using var file = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "SeedData", $"{country}.json")));
        return ProductDefinition.Parse(file.RootElement.GetProperty("definition").GetRawText());
    }

    [Theory]
    [InlineData("AE")]
    [InlineData("SA")]
    public void Seed_products_are_valid(string country) => Assert.Empty(Seed(country).Validate());

    [Fact]
    public void Expedite_needs_a_target_that_is_shorter_than_standard()
    {
        var sa = Seed("SA");
        Assert.Contains((sa with { Targets = null }).Validate(), p => p.Contains("expeditedHours", StringComparison.Ordinal));
        Assert.Contains((sa with { Targets = new ProcessingTargets(24, 48) }).Validate(), p => p.Contains("shorter", StringComparison.Ordinal));
        Assert.Contains((sa with { Targets = new ProcessingTargets(0, null) }).Validate(), p => p.Contains("between", StringComparison.Ordinal));
        Assert.Contains((sa with { Fees = [.. sa.Fees.Where(f => f.AppliesWhen != FeeConditions.Expedited)] }).Validate(), p => p.Contains("fee line", StringComparison.Ordinal));
        Assert.Equal(24, sa.Targets!.For(expedited: true));
        Assert.Equal(120, sa.Targets.For(expedited: false));
    }
}
