using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Messaging;
using Vnti.Infra.Services.Node;

namespace Vnti.UnitTests.Payments;

/// <summary>FR-PAY-008, 009: recipients, exemptions, included tax and pro rata spreading of refunds.</summary>
public sealed class FeeSettlementTests
{
    private static readonly ProductDefinition Product = new(
        "Synthetic", "SAR",
        [
            new FeeLineDefinition("base", "Fee", 300, FeeConditions.Always, FeeRecipients.Government, "GOV-1"),
            new FeeLineDefinition("service", "Service", 20, FeeConditions.Always, FeeRecipients.Platform, "PLT-1", 15),
            new FeeLineDefinition("levy", "Levy", 50, FeeConditions.Always, ExemptNationalities: ["JOR"]),
        ],
        [], 365, 90, false, [], new WorkflowDefinition([new("review", StepTypes.HumanTask, "end", Role: "officer"), new("end", StepTypes.End)]));

    [Fact]
    public void Exempt_nationalities_are_quoted_at_zero_and_marked()
    {
        var jordanian = FeeCalculator.Quote(Product, expedited: false, "JOR");
        Assert.Equal(320, jordanian.Total);
        Assert.True(jordanian.Lines.Single(l => l.Code == "levy").Exempted);
        Assert.Equal(FeeRecipients.Platform, jordanian.Lines.Single(l => l.Code == "service").Recipient);
        Assert.Equal(370, FeeCalculator.Quote(Product, expedited: false, "OMN").Total);
        Assert.DoesNotContain(Product.Validate(), p => p.StartsWith("fee", StringComparison.Ordinal));
    }

    [Fact]
    public void Fee_lines_validate_recipient_account_tax_and_nationality()
    {
        var bad = Product with
        {
            Fees = [new FeeLineDefinition("x", "X", 1, FeeConditions.Always, "operator", "bad code!", 120, ["jo"])],
        };
        var problems = bad.Validate();
        Assert.Contains(problems, p => p.Contains("recipient", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("account code", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("tax rate", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("alpha-3", StringComparison.Ordinal));
    }

    [Fact]
    public void Refunds_spread_in_proportion_and_the_last_line_takes_the_remainder()
    {
        var lines = FeeCalculator.Quote(Product, expedited: false, "JOR").Lines;
        Assert.Equal([("base", 30m), ("service", 2m)], FeeLedgerSpread(lines, 32));
        var odd = FeeLedgerSpread(lines, 10);
        Assert.Equal(10m, odd.Sum(x => x.Amount));
        Assert.Equal(9.38m, odd[0].Amount);
    }

    [Fact]
    public void Tax_is_the_included_share_at_the_line_rate()
    {
        Assert.Equal(2.61m, SvcFeeLedger.IncludedTax(20, 15));
        Assert.Equal(-0.26m, SvcFeeLedger.IncludedTax(-2, 15));
        Assert.Equal(0m, SvcFeeLedger.IncludedTax(300, null));
    }

    private static List<(string Code, decimal Amount)> FeeLedgerSpread(IReadOnlyList<FeeLineQuote> lines, decimal total) => [.. SvcFeeLedger.Spread(lines, total)];
}
