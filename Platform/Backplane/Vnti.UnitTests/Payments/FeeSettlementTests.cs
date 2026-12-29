using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Messaging;
using Vnti.Core.Services.Payments;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Assessments;
using Vnti.Infra.Services.Authorisations;
using Vnti.Infra.Services.Catalogue;
using Vnti.Infra.Services.Exchange;
using Vnti.Infra.Services.Integrations;
using Vnti.Infra.Services.Movement;
using Vnti.Infra.Services.Notifications;
using Vnti.Infra.Services.Payments;
using Vnti.Infra.Services.Scheduling;
using Vnti.Infra.Services.Trips;
using Vnti.Infra.Services.Wallet;
using Vnti.Infra.Settings;

namespace Vnti.UnitTests.Payments;

/// <summary>FR-PAY-008, 009: recipients, exemptions, included tax and pro rata spreading of chargebacks.</summary>
public sealed class FeeSettlementTests
{
    private static readonly ProductDefinition Product = new(
        "Synthetic", "JMD",
        [
            new FeeLineDefinition("base", "Fee", 300, FeeConditions.Always, FeeRecipients.Government, "GOV-1"),
            new FeeLineDefinition("levy", "Levy", 50, FeeConditions.Always, ExemptNationalities: ["JOR"]),
        ],
        [], 365, 90, false, [], new WorkflowDefinition([new("review", StepTypes.HumanTask, "end", Role: "officer"), new("end", StepTypes.End)]));

    /// <summary>ADR-032 A4: the operator's fee, from its signed schedule; not part of the product.</summary>
    private static readonly PlatformFee Fee = new("JM", "JMD", 20, 30, "Service", "PLT-1", 15, "v1");

    private static FeeQuote Priced(string nationality, bool expedited = false) =>
        Fee.AddTo(FeeCalculator.Quote(Product, expedited, nationality), expedited).Quote;

    [Fact]
    public void Exempt_nationalities_are_quoted_at_zero_and_marked()
    {
        var jordanian = Priced("JOR");
        Assert.Equal(320, jordanian.Total);
        Assert.True(jordanian.Lines.Single(l => l.Code == "levy").Exempted);
        var platform = jordanian.Lines.Single(l => l.Code == PlatformFee.LineCode);
        Assert.Equal(FeeRecipients.Platform, platform.Recipient);
        Assert.Equal(("PLT-1", 15m), (platform.AccountCode, platform.TaxRatePercent!.Value));
        Assert.Equal(370, Priced("OMN").Total);
        Assert.DoesNotContain(Product.Validate(), p => p.StartsWith("fee", StringComparison.Ordinal));
    }

    [Fact]
    public void The_platform_fee_follows_the_operator_schedule()
    {
        Assert.Equal(30, Fee.AddTo(FeeCalculator.Quote(Product with { ExpediteAvailable = true }, true, "OMN"), true).Quote.Lines.Single(l => l.Code == PlatformFee.LineCode).Amount);

        // Nothing charged by the government, nothing charged by the operator.
        var waived = new FeeQuote("JMD", [new FeeLineQuote("base", "Fee", 0, FeeRecipients.Government, Exempted: true)], 0);
        Assert.Same(waived, Fee.AddTo(waived, false).Quote);

        var (unchanged, reason) = (Fee with { Currency = "TTD" }).AddTo(FeeCalculator.Quote(Product, false, "OMN"), false);
        Assert.Equal(350, unchanged.Total);
        Assert.Contains("TTD", reason, StringComparison.Ordinal);
    }

    [Fact]
    public void A_product_may_not_carry_the_platform_fee_itself()
    {
        var problems = (Product with { Fees = [new FeeLineDefinition(PlatformFee.LineCode, "Ours", 20, FeeConditions.Always, FeeRecipients.Platform)] }).Validate();
        Assert.Contains(problems, p => p.Contains("recipient must be government", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("reserved", StringComparison.Ordinal));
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
    public void A_charged_back_amount_spreads_in_proportion_and_the_last_line_takes_the_remainder()
    {
        var lines = Priced("JOR").Lines;
        Assert.Equal([("base", 30m), (PlatformFee.LineCode, 2m)], FeeLedgerSpread(lines, 32));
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
