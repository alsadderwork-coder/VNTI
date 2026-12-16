using System.Globalization;

namespace Vnti.Simulation.Api;

public sealed record FinancialDocumentRequest(string TravellerRef, string FileName, string MediaType, string Content);

public sealed record OpenBankingRequest(string TravellerRef, string BankId, string ConsentReference);

/// <summary>
/// Synthetic Financial Document Intelligence and open-banking provider. Output shape follows the
/// VNTI port (classification, fields with confidence and provenance, transactions, pages). Behaviour
/// is chosen by tokens in the file name: payslip, unknown, badmath, dup, gap, fx, edited, stale,
/// lowfunds. Nothing is read from the file content beyond its presence.
/// </summary>
public static class SyntheticFinancialProvider
{
    public static object Analyse(FinancialDocumentRequest request) => Build(request.FileName.ToLowerInvariant(), "ocr", "sim-docintel", sourceVerified: false);

    public static object OpenBanking(OpenBankingRequest request) => Build($"open-banking {request.BankId}".ToLowerInvariant(), "open-banking", $"sim-bank:{request.BankId}", sourceVerified: true);

    private static object Build(string tokens, string method, string provider, bool sourceVerified)
    {
        bool Has(string token) => tokens.Contains(token, StringComparison.Ordinal);
        var ocr = method == "ocr";
        var fieldConfidence = ocr ? 0.94m : 1.0m;
        var pageSource = ocr ? "ocr" : "bank-api";

        if (Has("payslip"))
        {
            return new
            {
                documentClass = "Payslip",
                classConfidence = 0.91m,
                method,
                provider,
                fields = new[] { Field("employer", "SYNTHETIC EMPLOYER LLC", fieldConfidence, 1, pageSource), Field("currency", "USD", fieldConfidence, 1, pageSource), Field("monthly_income", "4200.00", 0.88m, 1, pageSource) },
                transactions = Array.Empty<object>(),
                pagesPresent = new[] { 1 },
                pageCount = 1,
                authenticityIndicators = Array.Empty<string>(),
                sourceVerified,
            };
        }

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var end = Has("stale") ? today.AddDays(-200) : today.AddDays(-10);
        var start = end.AddDays(-89);
        var currency = "USD";
        var salary = Has("lowfunds") ? 300m : 8000m;
        var balance = Has("lowfunds") ? 400m : 20000m;
        var opening = balance;
        var transactions = new List<object>();
        var page = 1;
        for (var month = 0; month < 3; month++)
        {
            var payday = start.AddDays(5 + (30 * month));
            balance += salary;
            transactions.Add(Transaction(payday, "SALARY SYNTHETIC EMPLOYER", salary, currency, balance, page));
            var rent = Has("lowfunds") ? -250m : -2500m;
            balance += rent;
            transactions.Add(Transaction(payday.AddDays(2), "RENT", rent, Has("fx") && month == 1 ? "EUR" : currency, balance, page));
            var groceries = Has("lowfunds") ? -40m : -600m;
            balance += groceries;
            transactions.Add(Transaction(payday.AddDays(9), "GROCERIES", groceries, currency, balance, page));
            page++;
        }

        if (Has("dup"))
        {
            transactions.Add(transactions[^1]);
        }

        var closing = Has("badmath") ? balance + 1500m : balance;
        var pages = Has("gap") ? new[] { 1, 3 } : new[] { 1, 2, 3 };
        var indicators = Has("edited") ? new[] { "PDF producer is an image editor; the text layer was modified after creation" } : Array.Empty<string>();
        return new
        {
            documentClass = Has("unknown") ? "Unknown" : "BankStatement",
            classConfidence = Has("unknown") ? 0.31m : 0.97m,
            method,
            provider,
            fields = new[]
            {
                Field("account_holder", "SYNTHETIC HOLDER", fieldConfidence, 1, pageSource),
                Field("bank", "SYNTHETIC BANK", fieldConfidence, 1, pageSource),
                Field("account_masked", "****4321", fieldConfidence, 1, pageSource),
                Field("currency", currency, fieldConfidence, 1, pageSource),
                Field("period_start", start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), fieldConfidence, 1, pageSource),
                Field("period_end", end.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), fieldConfidence, 1, pageSource),
                Field("opening_balance", opening.ToString("0.00", CultureInfo.InvariantCulture), fieldConfidence, 1, pageSource),
                Field("closing_balance", closing.ToString("0.00", CultureInfo.InvariantCulture), fieldConfidence, 3, pageSource),
            },
            transactions,
            pagesPresent = pages,
            pageCount = 3,
            authenticityIndicators = indicators,
            sourceVerified,
        };
    }

    private static object Field(string name, string value, decimal confidence, int page, string source) => new { name, value, confidence, page, source };

    private static object Transaction(DateOnly date, string description, decimal amount, string currency, decimal runningBalance, int page) =>
        new { date, description, amount, currency, runningBalance, confidence = 0.95m, page };
}
