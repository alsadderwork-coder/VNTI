using Vnti.Core.Services.Financial;

namespace Vnti.UnitTests.Financial;

public sealed class FinancialAnalysisTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);

    private static FinancialExtraction Statement(decimal closing, IReadOnlyList<ExtractedTransaction> transactions, IReadOnlyList<int>? pages = null, string method = FinancialMethods.Ocr, bool verified = false) => new(
        DocumentClasses.BankStatement, 0.97m, method, "test",
        [
            new("currency", "USD", 0.95m, 1, "ocr"),
            new("period_start", "2026-09-01", 0.95m, 1, "ocr"),
            new("period_end", "2026-11-30", 0.95m, 1, "ocr"),
            new("opening_balance", "1000.00", 0.95m, 1, "ocr"),
            new("closing_balance", closing.ToString(System.Globalization.CultureInfo.InvariantCulture), 0.9m, 3, "ocr"),
        ],
        transactions, pages ?? [1, 2, 3], 3, [], verified);

    private static readonly ExtractedTransaction[] Salary =
    [
        new(new DateOnly(2026, 9, 5), "SALARY ACME", 3000m, "USD", 4000m, 0.95m, 1),
        new(new DateOnly(2026, 10, 5), "SALARY ACME", 3000m, "USD", 7000m, 0.95m, 2),
        new(new DateOnly(2026, 11, 5), "SALARY ACME", 3100m, "USD", 10100m, 0.95m, 3),
        new(new DateOnly(2026, 11, 9), "RENT", -2000m, "USD", 8100m, 0.95m, 3),
    ];

    [Fact]
    public void Consistent_statement_has_no_issues_and_finds_recurring_income()
    {
        var result = FinancialAnalysis.Analyse(Statement(8100m, Salary), Now, false);
        Assert.Empty(result.Issues);
        Assert.True(result.Assertions.RecurringIncome);
        Assert.Equal(3033.33m, result.Assertions.MonthlyIncome);
        Assert.Equal(1000m, result.Assertions.MinimumBalance);
        Assert.False(result.Assertions.SourceVerified);
    }

    [Fact]
    public void Arithmetic_pages_and_duplicates_are_reported()
    {
        var result = FinancialAnalysis.Analyse(Statement(9999m, [.. Salary, Salary[3]], [1, 3]), Now, true);
        var codes = result.Issues.Select(i => i.Code).ToList();
        Assert.Contains("arithmetic", codes);
        Assert.Contains("missing-pages", codes);
        Assert.Contains("duplicate-transactions", codes);
        Assert.Contains("duplicate-document", codes);
        Assert.Contains("running-balance", codes);
    }

    [Fact]
    public void Currency_mismatch_and_dates_outside_the_period_are_reported()
    {
        ExtractedTransaction[] transactions = [new(new DateOnly(2026, 8, 1), "TRANSFER", 100m, "EUR", 1100m, 0.9m, 1)];
        var codes = FinancialAnalysis.Analyse(Statement(1100m, transactions), Now, false).Issues.Select(i => i.Code).ToList();
        Assert.Contains("currency-mismatch", codes);
        Assert.Contains("date-range", codes);
    }

    [Fact]
    public void Only_open_banking_marks_the_source_as_verified()
    {
        Assert.False(FinancialAnalysis.Analyse(Statement(8100m, Salary, verified: true), Now, false).Assertions.SourceVerified);
        Assert.True(FinancialAnalysis.Analyse(Statement(8100m, Salary, method: FinancialMethods.OpenBanking, verified: true), Now, false).Assertions.SourceVerified);
    }
}
