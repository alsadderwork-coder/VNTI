namespace Vnti.Core.Domain.Entities;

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
