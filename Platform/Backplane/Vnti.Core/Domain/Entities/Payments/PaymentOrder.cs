using Vnti.Core.Domain.Enums;
namespace Vnti.Core.Domain.Entities;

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

    /// <summary>ADR-074: set when the order buys an entry right at trip time rather than the application's fee.</summary>
    public virtual Guid? EntryRightId { get; set; }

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
