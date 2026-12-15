using System.Text.Json;
using NHibernate;
using Vnti.Core.Domain.Messaging;
using Vnti.Core.Domain.Shared;

namespace Vnti.Infra.Messaging;

/// <summary>Writes outbox rows in the caller's transaction (ADR-011). The relay delivers them after commit.</summary>
public static class Outbox
{
    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static async Task<OutboxMessage> EnqueueAsync<T>(
        this ISession session,
        string recipient,
        string messageType,
        string purpose,
        string correlationId,
        T payload,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        var message = OutboxMessage.Create(Guid.CreateVersion7(), recipient, messageType, purpose, correlationId, JsonSerializer.Serialize(payload, JsonOptions), now);
        await session.SaveAsync(message, cancellationToken);
        OutboxSignal.Notify();
        return message;
    }
}

/// <summary>Lets the relay wake early after a commit instead of waiting for its next poll.</summary>
public static class OutboxSignal
{
    private static readonly SemaphoreSlim Signal = new(0, 1);

    public static void Notify()
    {
        try
        {
            if (Signal.CurrentCount == 0)
            {
                Signal.Release();
            }
        }
        catch (SemaphoreFullException)
        {
            // Already signalled.
        }
    }

    public static Task<bool> WaitAsync(TimeSpan timeout, CancellationToken cancellationToken) => Signal.WaitAsync(timeout, cancellationToken);
}

/// <summary>A delivered message as a handler sees it: verified sender, purpose, correlation and payload.</summary>
public sealed record IncomingMessage(string MessageId, string Sender, string MessageType, string Purpose, string CorrelationId, JsonElement Payload)
{
    public T Read<T>() => Payload.Deserialize<T>(Outbox.JsonOptions) ?? throw new JsonException($"Empty {MessageType} payload.");
}

/// <summary>
/// Handles one message type. Runs inside the dispatcher's transaction with the inbox row, so a
/// message is applied exactly once per store. Handlers never commit.
/// </summary>
public interface IMessageHandler
{
    string MessageType { get; }

    string Purpose { get; }

    /// <summary>The store whose transaction the handler writes in (the home host owns two).</summary>
    StoreKind Store { get; }

    /// <summary>Whether this sender (a deployment id, or "local") may send this message type.</summary>
    bool AcceptsFrom(string sender);

    Task HandleAsync(IncomingMessage message, CancellationToken cancellationToken);
}
