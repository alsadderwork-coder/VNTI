namespace Vnti.Core.Domain.Enums;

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
