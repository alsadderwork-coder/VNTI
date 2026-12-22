using System.Text.Json;
using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Services;
using Vnti.Core.Services.Operator;
using Vnti.Core.Services.Payments;
using Vnti.Core.Services.Providers;
using Vnti.Infra.NHibernate;
using Vnti.Infra.Services.Audit;

namespace Vnti.Infra.Services.Operator;

public sealed record OperatorPaymentView(Guid Id, string Country, string? ApplicationNumber, string Description, decimal Amount, string Currency, string Status, decimal Refunded,
    IReadOnlyList<CheckoutLine> Lines, DateTimeOffset CreatedAt, DateTimeOffset? PaidAt, string CheckoutId);

/// <summary>
/// ADR-073: the operator side of a payment collected for a country in operator mode. Opens the checkout at the
/// operator's provider, applies the provider's events to the operator's ledger, and queues each event to be forwarded to
/// the node (the node keeps its own order, ledger and case flow). No traveller data is received or kept.
/// </summary>
public sealed class SvcOperatorPayments(UnitOfWork unitOfWork, SvcAudit audit, IPaymentProvider provider, OperatorSettings settings, TimeProvider timeProvider)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<OperatorCheckoutResponse> CheckoutAsync(string country, OperatorCheckoutRequest request, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        if (await session.GetAsync<OperatorPayment>(request.OrderId, cancellationToken) is { } existing)
        {
            if (existing.CountryCode != country)
            {
                throw ServiceProblemException.Conflict("order-taken", "this order belongs to another country");
            }

            return new OperatorCheckoutResponse(existing.CheckoutId, existing.CheckoutUrl);
        }

        if (request.Amount <= 0 || request.Currency.Length != 3)
        {
            throw ServiceProblemException.Invalid("amount", "the amount must be positive and the currency an ISO 4217 code");
        }

        var lines = request.Lines.Where(l => l.Amount > 0).ToList();
        if (lines.Count == 0 || lines.Sum(l => l.Amount) != request.Amount)
        {
            throw ServiceProblemException.Invalid("lines", "the fee lines must add up to the amount");
        }

        var description = $"{request.Description} · collected by {settings.Name} for {country}";
        var checkout = await provider.CreateCheckoutAsync(
            new CheckoutRequest(request.OrderId, request.Amount, request.Currency.ToUpperInvariant(), description, new Uri(request.ReturnUrl), new Uri(new Uri(settings.PublicBaseUrl), "/operator/v1/provider/webhook")),
            cancellationToken);
        var now = timeProvider.GetUtcNow();
        var payment = OperatorPayment.Create(request.OrderId, country, request.Reference, request.Description, request.Amount, request.Currency.ToUpperInvariant(),
            JsonSerializer.Serialize(lines, Json), checkout.CheckoutId, checkout.CheckoutUrl.ToString(), request.WebhookUrl, now);
        await session.SaveAsync(payment, cancellationToken);
        await audit.AppendAsync(session, new AuditEntry($"node:{country}", "operator.checkout", AuditOutcomes.Succeeded, country, TargetType: "payment", TargetId: payment.Id.ToString()), cancellationToken);
        return new OperatorCheckoutResponse(payment.CheckoutId, payment.CheckoutUrl);
    }

    /// <summary>Applies one provider event (already signature-checked) and queues it for the node. Idempotent by event id.</summary>
    public async Task ApplyProviderEventAsync(string body, CancellationToken cancellationToken)
    {
        var webhook = JsonSerializer.Deserialize<ProviderEvent>(body, Json) ?? throw ServiceProblemException.Invalid("body", "not a payment event");
        var session = unitOfWork.Session;
        if (await session.GetAsync<OperatorPaymentEvent>(webhook.EventId, cancellationToken) is not null)
        {
            return;
        }

        var payment = await session.GetAsync<OperatorPayment>(webhook.OrderId, global::NHibernate.LockMode.Upgrade, cancellationToken)
            ?? throw ServiceProblemException.NotFound("payment");
        if (payment.CheckoutId != webhook.CheckoutId)
        {
            throw ServiceProblemException.Invalid("checkout-mismatch", "checkout does not belong to this payment");
        }

        var now = timeProvider.GetUtcNow();
        await session.SaveAsync(OperatorPaymentEvent.Create(webhook.EventId, payment.Id, webhook.Type, body, now), cancellationToken);
        var lines = Lines(payment);
        switch (webhook.Type)
        {
            case PaymentEvents.CheckoutCompleted when payment.Status == OperatorPaymentStatuses.Open && webhook.Amount == payment.Amount:
                payment.Status = OperatorPaymentStatuses.Paid;
                payment.PaidAt = now;
                await LedgerAsync(payment, lines, payment.Amount, OperatorLedgerKinds.Collected, webhook.EventId, now, cancellationToken);
                break;
            case PaymentEvents.CheckoutFailed or PaymentEvents.CheckoutCancelled when payment.Status == OperatorPaymentStatuses.Open:
                payment.Status = OperatorPaymentStatuses.Failed;
                break;
            case PaymentEvents.RefundSucceeded when OperatorPaymentStatuses.Captured.Contains(payment.Status) && webhook.Amount > 0 && payment.Refunded < payment.Amount:
                var refund = Math.Min(webhook.Amount, payment.Amount - payment.Refunded);
                payment.Refunded += refund;
                payment.Status = payment.Refunded >= payment.Amount ? OperatorPaymentStatuses.Refunded : OperatorPaymentStatuses.PartiallyRefunded;
                await LedgerAsync(payment, lines, -refund, OperatorLedgerKinds.Refunded, webhook.EventId, now, cancellationToken);
                break;
            case PaymentEvents.DisputeOpened when OperatorPaymentStatuses.Captured.Contains(payment.Status):
                payment.Status = OperatorPaymentStatuses.Disputed;
                break;
            case PaymentEvents.DisputeWon when payment.Status == OperatorPaymentStatuses.Disputed:
                payment.Status = payment.Refunded > 0 ? OperatorPaymentStatuses.PartiallyRefunded : OperatorPaymentStatuses.Paid;
                break;
            case PaymentEvents.DisputeLost when payment.Status == OperatorPaymentStatuses.Disputed:
                payment.Status = OperatorPaymentStatuses.ChargedBack;
                await LedgerAsync(payment, lines, -(payment.Amount - payment.Refunded), OperatorLedgerKinds.ChargedBack, webhook.EventId, now, cancellationToken);
                break;
        }

        payment.UpdatedAt = now;
        await audit.AppendAsync(session, new AuditEntry("provider", $"operator.{webhook.Type}", AuditOutcomes.Succeeded, payment.CountryCode, TargetType: "payment", TargetId: payment.Id.ToString()), cancellationToken);
    }

    public async Task<OperatorRefundResponse> RefundAsync(string country, OperatorRefundRequest request, CancellationToken cancellationToken)
    {
        var payment = await unitOfWork.Session.Query<OperatorPayment>().SingleOrDefaultAsync(p => p.CheckoutId == request.CheckoutId && p.CountryCode == country, cancellationToken)
            ?? throw ServiceProblemException.NotFound("payment");
        var reference = await provider.RefundAsync(new RefundRequest(payment.CheckoutId, request.Amount, request.Currency, $"{country}:{request.IdempotencyKey}"), cancellationToken);
        await audit.AppendAsync(unitOfWork.Session, new AuditEntry($"node:{country}", "operator.refund-requested", AuditOutcomes.Succeeded, country, TargetType: "payment", TargetId: payment.Id.ToString()), cancellationToken);
        return new OperatorRefundResponse(reference);
    }

    /// <summary>The node's reconciliation view of its own payments (FR-PAY-009), from the operator's record.</summary>
    public async Task<IReadOnlyList<ProviderPaymentRecord>> RecordsAsync(string country, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        var payments = await unitOfWork.Session.Query<OperatorPayment>()
            .Where(p => p.CountryCode == country && p.CreatedAt >= from && p.CreatedAt < to).ToListAsync(cancellationToken);
        return payments.Select(p => new ProviderPaymentRecord(p.CheckoutId, p.Id, OperatorPaymentStatuses.Captured.Contains(p.Status) ? "paid" : p.Status,
            p.Amount, p.Currency, p.Refunded, p.Status == OperatorPaymentStatuses.ChargedBack)).ToList();
    }

    public async Task<(IReadOnlyList<OperatorPaymentView> Items, int Total)> ListAsync(string? country, string? status, DateTimeOffset? from, DateTimeOffset? to, int skip, int take, CancellationToken cancellationToken)
    {
        var query = unitOfWork.Session.Query<OperatorPayment>();
        if (!string.IsNullOrWhiteSpace(country))
        {
            var cc = country.Trim().ToUpperInvariant();
            query = query.Where(p => p.CountryCode == cc);
        }

        if (!string.IsNullOrWhiteSpace(status))
        {
            query = query.Where(p => p.Status == status);
        }

        if (from is { } f)
        {
            query = query.Where(p => p.CreatedAt >= f);
        }

        if (to is { } t)
        {
            query = query.Where(p => p.CreatedAt < t);
        }

        var total = await query.CountAsync(cancellationToken);
        var items = await query.OrderByDescending(p => p.CreatedAt).Skip(Math.Max(0, skip)).Take(Math.Clamp(take, 1, 200)).ToListAsync(cancellationToken);
        return (items.Select(View).ToList(), total);
    }

    public static OperatorPaymentView View(OperatorPayment p) =>
        new(p.Id, p.CountryCode, p.ApplicationNumber, p.Description, p.Amount, p.Currency, p.Status, p.Refunded, Lines(p), p.CreatedAt, p.PaidAt, p.CheckoutId);

    public static IReadOnlyList<CheckoutLine> Lines(OperatorPayment payment) =>
        JsonSerializer.Deserialize<List<CheckoutLine>>(payment.LinesJson, Json) ?? [];

    /// <summary>Spreads an amount over the lines in proportion to their amounts; the last line takes the rounding remainder.</summary>
    public static IReadOnlyList<(CheckoutLine Line, decimal Amount)> Spread(IReadOnlyList<CheckoutLine> lines, decimal total)
    {
        var charged = lines.Where(l => l.Amount > 0).ToList();
        var quoted = charged.Sum(l => l.Amount);
        var result = new List<(CheckoutLine, decimal)>();
        var remaining = total;
        for (var i = 0; i < charged.Count; i++)
        {
            var share = i == charged.Count - 1 ? remaining : decimal.Round(total * charged[i].Amount / quoted, 2, MidpointRounding.ToEven);
            remaining -= share;
            result.Add((charged[i], share));
        }

        return result;
    }

    public static string RecipientOf(string? recipient) => recipient == "platform" ? "platform" : "government";

    public static decimal IncludedTax(decimal amount, decimal? ratePercent) =>
        ratePercent is > 0 ? decimal.Round(amount * ratePercent.Value / (100 + ratePercent.Value), 2, MidpointRounding.ToEven) : 0;

    private async Task LedgerAsync(OperatorPayment payment, IReadOnlyList<CheckoutLine> lines, decimal total, string kind, string reference, DateTimeOffset now, CancellationToken cancellationToken)
    {
        foreach (var (line, amount) in Spread(lines, total))
        {
            await unitOfWork.Session.SaveAsync(OperatorLedgerEntry.Create(Guid.CreateVersion7(), payment.Id, payment.CountryCode, kind, line.Code, RecipientOf(line.Recipient), line.AccountCode,
                amount, IncludedTax(amount, line.TaxRatePercent), payment.Currency, reference, now), cancellationToken);
        }
    }

    private sealed record ProviderEvent(string EventId, string Type, string CheckoutId, Guid OrderId, decimal Amount, string Currency);
}
