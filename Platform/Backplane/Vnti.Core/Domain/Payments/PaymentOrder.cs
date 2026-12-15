namespace Vnti.Core.Domain.Payments;

/// <summary>
/// Payment order states (FR-PAY-006). The pilot provider captures at checkout, so authorised and
/// captured are one step (Paid); a provider with separate capture adds Authorised here.
/// </summary>
public enum PaymentStatus
{
    Pending,
    Paid,
    Failed,
    Cancelled,
    PartiallyRefunded,
    Refunded,
    Disputed,
    ChargedBack,
}

/// <summary>Payment for one application, priced from the pinned fee schedule (FR-PAY). The quote is kept as issued.</summary>
public class PaymentOrder
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual Guid ApplicationId { get; protected set; }
    public virtual decimal Amount { get; protected set; }
    public virtual string Currency { get; protected set; } = string.Empty;
    public virtual string QuoteJson { get; protected set; } = string.Empty;
    public virtual PaymentStatus Status { get; set; }
    public virtual string? ProviderCheckoutId { get; set; }
    public virtual string? CheckoutUrl { get; set; }
    public virtual DateTimeOffset CreatedAt { get; protected set; }
    public virtual DateTimeOffset? CompletedAt { get; set; }

    /// <summary>Refunds the provider confirmed.</summary>
    public virtual decimal RefundedAmount { get; set; }

    /// <summary>Refunds asked of the provider and not yet failed; never more than the amount paid.</summary>
    public virtual decimal RefundRequestedAmount { get; set; }

    protected PaymentOrder()
    {
    }

    public static PaymentOrder Create(Guid id, Guid applicationId, decimal amount, string currency, string quoteJson, DateTimeOffset now) => new()
    {
        Id = id,
        ApplicationId = applicationId,
        Amount = amount,
        Currency = currency,
        QuoteJson = quoteJson,
        Status = PaymentStatus.Pending,
        CreatedAt = now,
    };
}

/// <summary>A provider webhook event, stored once by its provider event id (idempotency).</summary>
public class PaymentEvent
{
    public virtual string Id { get; protected set; } = string.Empty;
    public virtual Guid PaymentOrderId { get; protected set; }
    public virtual string EventType { get; protected set; } = string.Empty;
    public virtual string PayloadJson { get; protected set; } = string.Empty;
    public virtual DateTimeOffset ReceivedAt { get; protected set; }

    protected PaymentEvent()
    {
    }

    public static PaymentEvent Create(string providerEventId, Guid paymentOrderId, string eventType, string payloadJson, DateTimeOffset now) => new()
    {
        Id = providerEventId,
        PaymentOrderId = paymentOrderId,
        EventType = eventType,
        PayloadJson = payloadJson,
        ReceivedAt = now,
    };
}

public enum LedgerEntryKind
{
    Collected,
    Refunded,
    ChargedBack,

    /// <summary>A fee line waived by an exemption: the amount not charged, for reporting only.</summary>
    Exempted,
}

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
