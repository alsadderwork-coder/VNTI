namespace Vnti.Core.Domain.Entities;

/// <summary>
/// A message written in the same transaction as the change that caused it (ADR-011). The relay
/// delivers it: to a federation peer (signed envelope) or to an in-process handler ("local").
/// </summary>
public class OutboxMessage
{
    public const string LocalRecipient = "local";

    public virtual Guid Id { get; protected set; }
    public virtual string Recipient { get; protected set; } = string.Empty;
    public virtual string MessageType { get; protected set; } = string.Empty;
    public virtual string Purpose { get; protected set; } = string.Empty;
    public virtual string CorrelationId { get; protected set; } = string.Empty;
    public virtual string PayloadJson { get; protected set; } = string.Empty;
    public virtual DateTimeOffset CreatedAt { get; protected set; }
    public virtual DateTimeOffset NextAttemptAt { get; set; }
    public virtual DateTimeOffset? DispatchedAt { get; set; }
    public virtual int Attempts { get; set; }
    public virtual string? LastError { get; set; }

    protected OutboxMessage()
    {
    }

    /// <summary>Replaces the payload once delivered, to drop content the sender must not keep (ADR-040 attachments).</summary>
    public virtual void ReplacePayload(string payloadJson) => PayloadJson = payloadJson;

    public static OutboxMessage Create(Guid id, string recipient, string messageType, string purpose, string correlationId, string payloadJson, DateTimeOffset now) => new()
    {
        Id = id,
        Recipient = recipient,
        MessageType = messageType,
        Purpose = purpose,
        CorrelationId = correlationId,
        PayloadJson = payloadJson,
        CreatedAt = now,
        NextAttemptAt = now,
    };
}
