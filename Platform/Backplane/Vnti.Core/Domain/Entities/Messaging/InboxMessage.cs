namespace Vnti.Core.Domain.Entities;

/// <summary>A federation message already processed (durable de-duplication across restarts and replicas).</summary>
public class InboxMessage
{
    public virtual string Id { get; protected set; } = string.Empty;
    public virtual string MessageType { get; protected set; } = string.Empty;
    public virtual DateTimeOffset ReceivedAt { get; protected set; }

    protected InboxMessage()
    {
    }

    public static InboxMessage Create(string id, string messageType, DateTimeOffset now) => new() { Id = id, MessageType = messageType, ReceivedAt = now };
}
