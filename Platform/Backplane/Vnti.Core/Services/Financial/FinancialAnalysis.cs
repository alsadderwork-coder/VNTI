using System.Globalization;
using Vnti.Core.Services.Messaging;

namespace Vnti.Core.Services.Financial;

/// <summary>One extracted field with its confidence and provenance (FR-FIN-007).</summary>
public sealed record ExtractedField(string Name, string Value, decimal Confidence, int? Page, string Source);

public sealed record ExtractedTransaction(DateOnly Date, string Description, decimal Amount, string Currency, decimal? RunningBalance, decimal Confidence, int? Page);

/// <summary>
/// What a financial document intelligence or open-banking provider returned (FR-FIN-005..007, 016).
/// Method is "ocr" for document extraction or "open-banking" for an authorised bank connection;
/// SourceVerified is true only when the bank itself supplied the data.
/// </summary>
public sealed record FinancialExtraction(
    string DocumentClass,
    decimal ClassConfidence,
    string Method,
    string Provider,
    IReadOnlyList<ExtractedField> Fields,
    IReadOnlyList<ExtractedTransaction> Transactions,
    IReadOnlyList<int> PagesPresent,
    int? PageCount,
    IReadOnlyList<string> AuthenticityIndicators,
    bool SourceVerified);

public sealed record FinancialIssue(string Code, string Detail);

public sealed record FinancialAnalysisResult(IReadOnlyList<FinancialIssue> Issues, FinancialAssertionsV1 Assertions);

public static class DocumentClasses
{
    public const string BankStatement = "BankStatement";
    public const string SalaryCertificate = "SalaryCertificate";
    public const string Payslip = "Payslip";
    public const string TaxDocument = "TaxDocument";
    public const string Sponsorship = "SponsorshipLetter";
    public const string Unknown = "Unknown";

    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal) { BankStatement, SalaryCertificate, Payslip, TaxDocument, Sponsorship };
}

/// <summary>
/// ADR-063 (walkthrough item 12): each financial document class is also a document type a destination receives as a
/// file (with the figures VNTI extracted). Codes follow the attachment requirement codes.
/// </summary>
public static class FinancialAttachmentCodes
{
    public static readonly IReadOnlyDictionary<string, string> ByClass = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [DocumentClasses.BankStatement] = "bank-statement",
        [DocumentClasses.SalaryCertificate] = "salary-certificate",
        [DocumentClasses.Payslip] = "payslip",
        [DocumentClasses.TaxDocument] = "tax-document",
        [DocumentClasses.Sponsorship] = "sponsorship-letter",
    };

    public static readonly IReadOnlySet<string> All = new HashSet<string>(ByClass.Values, StringComparer.Ordinal);

    /// <summary>The largest financial file a destination accepts (the home service's own upload limit).</summary>
    public const int MaxBytes = 5 * 1024 * 1024;

    public static readonly IReadOnlyList<string> MediaTypes = ["application/pdf", "image/jpeg", "image/png"];

    public static string? CodeFor(string? documentClass) => documentClass is not null && ByClass.TryGetValue(documentClass, out var code) ? code : null;

    public static string? ClassFor(string code) => ByClass.FirstOrDefault(p => p.Value == code).Key;
}

/// <summary>
/// VNTI's own validation and analysis of extracted financial data (FR-FIN-008, 009, 010, 012). The
/// provider extracts; VNTI checks arithmetic, running balances, duplicates, missing pages, dates and
/// currencies, and derives the assertions a destination may receive. OCR confidence is never taken
/// as proof of authenticity: SourceVerified stays false for OCR whatever its confidence.
/// </summary>
public static class FinancialAnalysis
{
    private const decimal Tolerance = 0.01m;

    public static FinancialAnalysisResult Analyse(FinancialExtraction extraction, DateTimeOffset now, bool duplicateDocumentHash)
    {
        var issues = new List<FinancialIssue>();
        string? Field(string name) => extraction.Fields.FirstOrDefault(f => f.Name == name)?.Value;
        decimal? Money(string name) => decimal.TryParse(Field(name), NumberStyles.Number, CultureInfo.InvariantCulture, out var value) ? value : null;
        DateOnly? Date(string name) => DateOnly.TryParseExact(Field(name), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var value) ? value : null;

        if (extraction.DocumentClass == DocumentClasses.Unknown || !DocumentClasses.All.Contains(extraction.DocumentClass))
        {
            issues.Add(new("unclassified", "the document could not be classified as a supported financial document"));
        }

        var currency = Field("currency");
        var opening = Money("opening_balance");
        var closing = Money("closing_balance");
        var periodStart = Date("period_start");
        var periodEnd = Date("period_end");
        var transactions = extraction.Transactions.OrderBy(t => t.Date).ToList();
        var credits = transactions.Where(t => t.Amount > 0).Sum(t => t.Amount);
        var debits = -transactions.Where(t => t.Amount < 0).Sum(t => t.Amount);

        if (extraction.DocumentClass == DocumentClasses.BankStatement)
        {
            if (opening is { } o && closing is { } c && transactions.Count > 0 && Math.Abs(o + credits - debits - c) > Tolerance)
            {
                issues.Add(new("arithmetic", $"opening {o} plus credits {credits} minus debits {debits} does not equal closing {c}"));
            }

            decimal? previous = opening;
            foreach (var t in extraction.Transactions)
            {
                if (previous is { } p && t.RunningBalance is { } r && Math.Abs(p + t.Amount - r) > Tolerance)
                {
                    issues.Add(new("running-balance", $"running balance on {t.Date:yyyy-MM-dd} ({r}) does not follow from the previous balance"));
                    break;
                }

                previous = t.RunningBalance ?? (previous is null ? null : previous + t.Amount);
            }
        }

        var duplicates = transactions.GroupBy(t => (t.Date, t.Amount, t.Description.Trim().ToUpperInvariant())).Where(g => g.Count() > 1).ToList();
        if (duplicates.Count > 0)
        {
            issues.Add(new("duplicate-transactions", $"{duplicates.Count} transaction(s) appear more than once"));
        }

        if (extraction.PageCount is { } pages && Enumerable.Range(1, pages).Except(extraction.PagesPresent).ToList() is { Count: > 0 } missing)
        {
            issues.Add(new("missing-pages", $"page(s) {string.Join(", ", missing)} of {pages} are missing"));
        }

        var today = DateOnly.FromDateTime(now.UtcDateTime);
        if (periodStart is { } ps && periodEnd is { } pe)
        {
            if (pe < ps || pe > today)
            {
                issues.Add(new("date-range", "the statement period is inverted or ends in the future"));
            }
            else if (transactions.Any(t => t.Date < ps || t.Date > pe))
            {
                issues.Add(new("date-range", "transactions fall outside the statement period"));
            }
            else if (today.DayNumber - pe.DayNumber > 120)
            {
                issues.Add(new("stale", $"the statement ended {today.DayNumber - pe.DayNumber} days ago"));
            }
        }

        if (currency is not null && transactions.Any(t => !string.Equals(t.Currency, currency, StringComparison.OrdinalIgnoreCase)))
        {
            issues.Add(new("currency-mismatch", "transactions use a currency other than the statement currency"));
        }

        if (duplicateDocumentHash)
        {
            issues.Add(new("duplicate-document", "an identical file was already submitted for another profile"));
        }

        foreach (var indicator in extraction.AuthenticityIndicators)
        {
            issues.Add(new("authenticity-indicator", indicator));
        }

        // FR-FIN-012: balances and regular income where the data allows.
        decimal? average = null;
        decimal? minimum = null;
        var balances = transactions.Where(t => t.RunningBalance is not null).Select(t => t.RunningBalance!.Value).ToList();
        if (opening is { } open)
        {
            balances.Insert(0, open);
        }

        if (balances.Count > 0)
        {
            average = decimal.Round(balances.Average(), 2);
            minimum = balances.Min();
        }

        var recurring = transactions
            .Where(t => t.Amount > 0)
            .GroupBy(t => t.Description.Trim().ToUpperInvariant())
            .Select(g => (Months: g.Select(t => (t.Date.Year, t.Date.Month)).Distinct().Count(), Amounts: g.Select(t => t.Amount).ToList()))
            .Where(g => g.Months >= 2 && g.Amounts.Max() <= g.Amounts.Min() * 1.1m)
            .OrderByDescending(g => g.Amounts.Average())
            .FirstOrDefault();
        decimal? monthlyIncome = recurring.Months >= 2 ? decimal.Round(recurring.Amounts.Average(), 2) : Money("monthly_income");

        var confidences = extraction.Fields.Select(f => f.Confidence).Concat(transactions.Select(t => t.Confidence)).ToList();
        var assertions = new FinancialAssertionsV1(
            extraction.DocumentClass,
            extraction.Method,
            extraction.SourceVerified && extraction.Method == FinancialMethods.OpenBanking,
            currency?.ToUpperInvariant(),
            periodStart,
            periodEnd,
            opening,
            closing,
            average,
            minimum,
            recurring.Months >= 2,
            monthlyIncome,
            confidences.Count == 0 ? null : confidences.Min(),
            issues.Select(i => i.Code).Distinct(StringComparer.Ordinal).ToList(),
            now);
        return new FinancialAnalysisResult(issues, assertions);
    }
}

public static class FinancialMethods
{
    public const string Ocr = "ocr";
    public const string OpenBanking = "open-banking";
}
