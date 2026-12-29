using Vnti.Core.Domain.Enums;

namespace Vnti.Core.Services.Payments;

/// <summary>
/// Provider webhook event types the node understands (FR-PAY-006). Fees are not refundable (ADR-084), so an event about a
/// refund the provider made on its own is only received and audited.
/// </summary>
public static class PaymentEvents
{
    public const string CheckoutCompleted = "checkout.completed";
    public const string CheckoutFailed = "checkout.failed";
    public const string CheckoutCancelled = "checkout.cancelled";
    public const string DisputeOpened = "dispute.opened";
    public const string DisputeWon = "dispute.won";
    public const string DisputeLost = "dispute.lost";
}

/// <summary>
/// Which payment state a provider event leads to. Pure, so the transitions are tested without a
/// database. Null means the event does not apply in the current state and only its receipt is kept.
/// </summary>
public static class PaymentLifecycle
{
    public static bool IsSettled(PaymentStatus status) =>
        status is PaymentStatus.Paid or PaymentStatus.Disputed or PaymentStatus.ChargedBack;

    /// <summary>A checkout can still be paid after a decline or a cancelled attempt: the traveller retries the same checkout.</summary>
    public static PaymentStatus? AfterCheckout(PaymentStatus current, string eventType) => eventType switch
    {
        PaymentEvents.CheckoutCompleted when !IsSettled(current) => PaymentStatus.Paid,
        PaymentEvents.CheckoutFailed when !IsSettled(current) => PaymentStatus.Failed,
        PaymentEvents.CheckoutCancelled when !IsSettled(current) => PaymentStatus.Cancelled,
        _ => null,
    };

    public static PaymentStatus? AfterDispute(PaymentStatus current, string eventType) => eventType switch
    {
        PaymentEvents.DisputeOpened when current == PaymentStatus.Paid => PaymentStatus.Disputed,
        PaymentEvents.DisputeWon when current == PaymentStatus.Disputed => PaymentStatus.Paid,
        PaymentEvents.DisputeLost when current == PaymentStatus.Disputed => PaymentStatus.ChargedBack,
        _ => null,
    };
}
