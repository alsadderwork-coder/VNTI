using Vnti.Core.Domain.Enums;
namespace Vnti.Core.Domain.Entities;

/// <summary>
/// Append-only fee ledger of a destination (FR-PAY-008, 009): every collected, refunded, charged-back or
/// exempted amount by fee line, recipient (government or platform) and account code. Refunds and
/// chargebacks are spread over the order's lines in proportion to their amounts. Amounts are signed:
/// money returned is negative. Tax is the included share at the line's rate.
/// </summary>
public class FeeLedgerEntry
{
    public virtual Guid Id { get; protected set; }
    public virtual Guid? PaymentOrderId { get; protected set; }
    public virtual Guid ApplicationId { get; protected set; }
    public virtual LedgerEntryKind Kind { get; protected set; }
    public virtual string LineCode { get; protected set; } = string.Empty;
    public virtual string Recipient { get; protected set; } = string.Empty;
    public virtual string? AccountCode { get; protected set; }
    public virtual decimal Amount { get; protected set; }
    public virtual decimal TaxAmount { get; protected set; }
    public virtual string Currency { get; protected set; } = string.Empty;
    public virtual string? Reference { get; protected set; }
    public virtual DateTimeOffset OccurredAt { get; protected set; }

    protected FeeLedgerEntry()
    {
    }

    public static FeeLedgerEntry Create(Guid id, Guid? paymentOrderId, Guid applicationId, LedgerEntryKind kind, string lineCode, string recipient, string? accountCode, decimal amount, decimal taxAmount, string currency, string? reference, DateTimeOffset now) => new()
    {
        Id = id,
        PaymentOrderId = paymentOrderId,
        ApplicationId = applicationId,
        Kind = kind,
        LineCode = lineCode,
        Recipient = recipient,
        AccountCode = accountCode,
        Amount = amount,
        TaxAmount = taxAmount,
        Currency = currency,
        Reference = reference,
        OccurredAt = now,
    };
}
