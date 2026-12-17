using System.Text.Json;
using NHibernate.Linq;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Messaging;
using Vnti.Core.Services.Providers;
using Vnti.Infra.Messaging;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Assessments;
using Vnti.Infra.Services.Authorisations;
using Vnti.Infra.Services.Catalogue;
using Vnti.Infra.Services.Exchange;
using Vnti.Infra.Services.Integrations;
using Vnti.Infra.Services.Movement;
using Vnti.Infra.Services.Notifications;
using Vnti.Infra.Services.Reporting;
using Vnti.Infra.Services.Scheduling;
using Vnti.Infra.Services.Trips;
using Vnti.Infra.Services.Wallet;
using Vnti.Infra.Settings;

namespace Vnti.Infra.Services.Payments;

/// <summary>
/// Writes the fee ledger (FR-PAY-008): what was collected, refunded, charged back or exempted, by fee
/// line, recipient (government or platform) and account code. Called inside the transaction that
/// changed the payment, so the ledger and the order never disagree.
/// </summary>
public sealed class SvcFeeLedger(UnitOfWork unitOfWork, TimeProvider timeProvider)
{
    /// <summary>Lines waived for the applicant's nationality, recorded when the fee is quoted.</summary>
    public async Task RecordExemptionsAsync(DestinationApplication application, ProductDefinition definition, FeeQuote quote, Guid? orderId, CancellationToken cancellationToken)
    {
        foreach (var line in quote.Lines.Where(l => l.Exempted))
        {
            var fee = definition.Fees.Single(f => f.Code == line.Code);
            await SaveAsync(orderId, application.Id, LedgerEntryKind.Exempted, fee, fee.Amount, quote.Currency, "exempt nationality", cancellationToken);
        }
    }

    /// <summary>ADR-049 decision 4: another member collected this application's fee; it owes it to this country under its periodic statement.</summary>
    public async Task CollectedByMemberAsync(DestinationApplication application, ProductDefinition definition, FeeQuote quote, PrepaidV1 prepaid, CancellationToken cancellationToken)
    {
        foreach (var (code, amount) in Spread(quote.Lines, quote.Total))
        {
            await SaveAsync(null, application.Id, LedgerEntryKind.CollectedByMember, LineDefinition(definition, quote, code), amount, quote.Currency, $"member:{prepaid.Collector} {prepaid.Reference}", cancellationToken);
        }
    }

    public Task CollectedAsync(PaymentOrder order, ProductDefinition definition, string reference, CancellationToken cancellationToken) =>
        SpreadAsync(order, definition, order.Amount, LedgerEntryKind.Collected, reference, cancellationToken);

    /// <param name="only">The lines the refund comes off (ADR-049: the share collected for other countries); all charged lines when null.</param>
    public Task RefundedAsync(PaymentOrder order, ProductDefinition definition, decimal amount, string reference, CancellationToken cancellationToken, Func<FeeLineQuote, bool>? only = null) =>
        SpreadAsync(order, definition, -amount, LedgerEntryKind.Refunded, reference, cancellationToken, only);

    public Task ChargedBackAsync(PaymentOrder order, ProductDefinition definition, decimal amount, string reference, CancellationToken cancellationToken) =>
        SpreadAsync(order, definition, -amount, LedgerEntryKind.ChargedBack, reference, cancellationToken);

    /// <summary>Spreads an amount over the order's charged lines in proportion to their amounts; the last line takes the rounding remainder.</summary>
    public static IReadOnlyList<(string Code, decimal Amount)> Spread(IReadOnlyList<FeeLineQuote> lines, decimal total)
    {
        var charged = lines.Where(l => l.Amount > 0).ToList();
        var quoted = charged.Sum(l => l.Amount);
        var result = new List<(string, decimal)>();
        var remaining = total;
        for (var i = 0; i < charged.Count; i++)
        {
            var share = i == charged.Count - 1 ? remaining : decimal.Round(total * charged[i].Amount / quoted, 2, MidpointRounding.ToEven);
            remaining -= share;
            result.Add((charged[i].Code, share));
        }

        return result;
    }

    /// <summary>The tax included in an amount at a rate, rounded to cents.</summary>
    public static decimal IncludedTax(decimal amount, decimal? ratePercent) =>
        ratePercent is > 0 ? decimal.Round(amount * ratePercent.Value / (100 + ratePercent.Value), 2, MidpointRounding.ToEven) : 0;

    private async Task SpreadAsync(PaymentOrder order, ProductDefinition definition, decimal total, LedgerEntryKind kind, string reference, CancellationToken cancellationToken, Func<FeeLineQuote, bool>? only = null)
    {
        var quote = JsonSerializer.Deserialize<FeeQuote>(order.QuoteJson, Outbox.JsonOptions)!;
        var lines = only is null ? quote.Lines : quote.Lines.Where(only).ToList();
        foreach (var (code, amount) in Spread(lines.Count > 0 ? lines : quote.Lines, total))
        {
            await SaveAsync(order.Id, order.ApplicationId, kind, LineDefinition(definition, quote, code), amount, order.Currency, reference, cancellationToken);
        }
    }

    /// <summary>The product's line, or a line the quote carries itself (ADR-032: the operator's platform fee).</summary>
    private static FeeLineDefinition LineDefinition(ProductDefinition definition, FeeQuote quote, string code) =>
        definition.Fees.SingleOrDefault(f => f.Code == code)
        ?? quote.Lines.Where(l => l.Code == code).Select(l => new FeeLineDefinition(l.Code, l.Label, l.Amount, FeeConditions.Always, l.Recipient, l.AccountCode, l.TaxRatePercent)).Single();

    private Task SaveAsync(Guid? orderId, Guid applicationId, LedgerEntryKind kind, FeeLineDefinition fee, decimal amount, string currency, string? reference, CancellationToken cancellationToken) =>
        unitOfWork.Session.SaveAsync(FeeLedgerEntry.Create(
            Guid.CreateVersion7(), orderId, applicationId, kind, fee.Code, FeeRecipients.Of(fee.Recipient), fee.AccountCode,
            amount, IncludedTax(amount, fee.TaxRatePercent), currency, reference, timeProvider.GetUtcNow()), cancellationToken);
}

public sealed record SettlementLine(string Recipient, string LineCode, string? AccountCode, string Currency, decimal Collected, decimal Refunded, decimal ChargedBack, decimal Net, decimal Tax, int Exemptions, decimal ExemptedAmount);

public sealed record RecipientTotal(string Recipient, string Currency, decimal Collected, decimal Refunded, decimal ChargedBack, decimal Net, decimal Tax);

public sealed record ReconciliationIssue(Guid OrderId, string? CheckoutId, string Issue, decimal? VntiAmount, decimal? ProviderAmount, string? VntiStatus, string? ProviderStatus);

public sealed record ReconciliationResult(bool ProviderAvailable, int Orders, int Matched, IReadOnlyList<ReconciliationIssue> Issues);

public sealed record SettlementReport(string Country, DateTimeOffset From, DateTimeOffset To, IReadOnlyList<SettlementLine> Lines, IReadOnlyList<RecipientTotal> Totals, ReconciliationResult Reconciliation, DateTimeOffset GeneratedAt);

/// <summary>
/// Per-country settlement for a period (FR-PAY-009): the ledger by line, recipient and account code
/// (collected, refunded, charged back, net, included tax, exemptions), totals per recipient so the
/// platform's share is separate from the government's (FR-PAY-008), and a reconciliation of this
/// node's orders against the payment provider's own record. Amounts and codes only, no personal data.
/// </summary>
public sealed class SvcSettlement(UnitOfWork unitOfWork, IPaymentProvider payments, NodeSettings node, TimeProvider timeProvider)
{
    private static readonly PaymentStatus[] Captured = [PaymentStatus.Paid, PaymentStatus.PartiallyRefunded, PaymentStatus.Refunded, PaymentStatus.Disputed, PaymentStatus.ChargedBack];

    public async Task<SettlementReport> BuildAsync(DateTimeOffset? from, DateTimeOffset? to, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var end = to ?? now;
        var start = from ?? end.AddDays(-30);
        var session = unitOfWork.Session;
        var entries = await session.Query<FeeLedgerEntry>().Where(e => e.OccurredAt >= start && e.OccurredAt < end).ToListAsync(cancellationToken);

        var lines = entries
            .GroupBy(e => (e.Recipient, e.LineCode, e.AccountCode, e.Currency))
            .OrderBy(g => g.Key.Recipient, StringComparer.Ordinal).ThenBy(g => g.Key.LineCode, StringComparer.Ordinal)
            .Select(g =>
            {
                var money = g.Where(e => e.Kind != LedgerEntryKind.Exempted).ToList();
                return new SettlementLine(
                    g.Key.Recipient, g.Key.LineCode, g.Key.AccountCode, g.Key.Currency,
                    Sum(money, LedgerEntryKind.Collected), Sum(money, LedgerEntryKind.Refunded), Sum(money, LedgerEntryKind.ChargedBack),
                    money.Sum(e => e.Amount), money.Sum(e => e.TaxAmount),
                    g.Count(e => e.Kind == LedgerEntryKind.Exempted), g.Where(e => e.Kind == LedgerEntryKind.Exempted).Sum(e => e.Amount));
            }).ToList();
        var totals = lines.GroupBy(l => (l.Recipient, l.Currency))
            .Select(g => new RecipientTotal(g.Key.Recipient, g.Key.Currency, g.Sum(l => l.Collected), g.Sum(l => l.Refunded), g.Sum(l => l.ChargedBack), g.Sum(l => l.Net), g.Sum(l => l.Tax)))
            .ToList();

        return new SettlementReport(node.CountryValue, start, end, lines, totals, await ReconcileAsync(start, end, cancellationToken), now);
    }

    private static decimal Sum(IEnumerable<FeeLedgerEntry> entries, LedgerEntryKind kind) => entries.Where(e => e.Kind == kind).Sum(e => e.Amount);

    /// <summary>Compares the orders opened in the period with the provider's record of the same checkouts.</summary>
    private async Task<ReconciliationResult> ReconcileAsync(DateTimeOffset start, DateTimeOffset end, CancellationToken cancellationToken)
    {
        var orders = await unitOfWork.Session.Query<PaymentOrder>().Where(o => o.CreatedAt >= start && o.CreatedAt < end && o.ProviderCheckoutId != null).ToListAsync(cancellationToken);
        IReadOnlyList<ProviderPaymentRecord> provider;
        try
        {
            provider = await payments.SettlementAsync(start, end, cancellationToken);
        }
        catch (ProviderUnavailableException)
        {
            return new ReconciliationResult(false, orders.Count, 0, []);
        }

        var byCheckout = provider.ToDictionary(p => p.CheckoutId, StringComparer.Ordinal);
        var issues = new List<ReconciliationIssue>();
        var matched = 0;
        foreach (var order in orders)
        {
            var captured = Captured.Contains(order.Status);
            if (!byCheckout.Remove(order.ProviderCheckoutId!, out var record))
            {
                issues.Add(new ReconciliationIssue(order.Id, order.ProviderCheckoutId, "not-at-provider", order.Amount, null, order.Status.ToString(), null));
                continue;
            }

            var providerCaptured = record.Status == "paid";
            string? issue = (captured, providerCaptured) switch
            {
                (false, true) => "captured-at-provider-only",
                (true, false) => "captured-at-vnti-only",
                _ when record.Amount != order.Amount || !string.Equals(record.Currency, order.Currency, StringComparison.OrdinalIgnoreCase) => "amount-differs",
                _ when captured && record.Refunded != order.RefundedAmount => "refund-differs",
                _ when record.ChargedBack != (order.Status == PaymentStatus.ChargedBack) => "chargeback-differs",
                _ => null,
            };
            if (issue is null)
            {
                matched++;
            }
            else
            {
                issues.Add(new ReconciliationIssue(order.Id, order.ProviderCheckoutId, issue, order.Amount, record.Amount, order.Status.ToString(), record.Status));
            }
        }

        // Anything the provider holds for this merchant that this node does not know.
        issues.AddRange(byCheckout.Values.Select(r => new ReconciliationIssue(r.OrderId, r.CheckoutId, "unknown-to-vnti", null, r.Amount, null, r.Status)));
        return new ReconciliationResult(true, orders.Count, matched, issues);
    }
}

/// <summary>
/// What a country owes the operator for a period (ADR-032 A5): the platform lines of the settlement report, net of
/// refunds and chargebacks, with included tax. Signed by the node so the operator can check it against the member
/// list; amounts and codes only.
/// </summary>
public sealed record PlatformStatement(string Deployment, string Country, DateTimeOffset From, DateTimeOffset To, IReadOnlyList<SettlementLine> Lines, IReadOnlyList<RecipientTotal> Totals, DateTimeOffset GeneratedAt)
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static PlatformStatement Of(SettlementReport report, string deployment)
    {
        ArgumentNullException.ThrowIfNull(report);
        return new PlatformStatement(
            deployment, report.Country, report.From, report.To,
            report.Lines.Where(l => l.Recipient == FeeRecipients.Platform).ToList(),
            report.Totals.Where(t => t.Recipient == FeeRecipients.Platform).ToList(),
            report.GeneratedAt);
    }
}
