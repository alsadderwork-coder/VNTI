using System.Text.Json;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NHibernate;
using Vnti.Core.Domain.Messaging;
using Vnti.Federation;
using Vnti.Infra.Messaging;

namespace Vnti.Api.Common.Federation;

/// <summary>
/// Delivers committed outbox rows (ADR-011): local messages to the in-process dispatcher, peer
/// messages as signed envelopes. Rows are claimed with FOR UPDATE SKIP LOCKED, so several replicas
/// can run the relay. Failures back off exponentially up to five minutes; delivery is at least once
/// and receivers de-duplicate by stable message id.
/// </summary>
public sealed partial class OutboxRelay(
    IReadOnlyList<ISessionFactory> stores,
    MessageDispatcher dispatcher,
    IFederationTransport transport,
    EnvelopeSigner signer,
    FederationOptions options,
    string selfDeploymentId,
    TimeProvider timeProvider,
    ILogger<OutboxRelay> logger) : BackgroundService
{
    private const int BatchSize = 20;
    private const int MaxAttempts = 50;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var delivered = 0;
            foreach (var store in stores)
            {
                try
                {
                    delivered += await RelayBatchAsync(store, stoppingToken);
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    LogRelayFailure(logger, e);
                }
            }

            if (delivered == 0)
            {
                try
                {
                    await OutboxSignal.WaitAsync(TimeSpan.FromMilliseconds(options.RelayPollMilliseconds), stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }
    }

    /// <summary>Relays one batch from one store. Public for tests that drive delivery step by step.</summary>
    public async Task<int> RelayBatchAsync(ISessionFactory store, CancellationToken cancellationToken)
    {
        using var session = store.OpenSession();
        using var transaction = session.BeginTransaction();
        var batch = await session.CreateSQLQuery(
                "SELECT {m.*} FROM outbox_message m WHERE m.dispatched_at IS NULL AND m.next_attempt_at <= now() ORDER BY m.next_attempt_at LIMIT :batch FOR UPDATE SKIP LOCKED")
            .AddEntity("m", typeof(OutboxMessage))
            .SetInt32("batch", BatchSize)
            .ListAsync<OutboxMessage>(cancellationToken);

        foreach (var message in batch)
        {
            var now = timeProvider.GetUtcNow();
            try
            {
                await DeliverAsync(message, cancellationToken);
                message.DispatchedAt = now;
                message.LastError = null;
                if (WithoutAttachmentContent(message.PayloadJson) is { } stripped)
                {
                    message.ReplacePayload(stripped);
                }
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                message.Attempts++;
                message.LastError = e.Message.Length > 1000 ? e.Message[..1000] : e.Message;
                var backoff = TimeSpan.FromSeconds(Math.Min(300, Math.Pow(2, Math.Min(message.Attempts, 9))));
                message.NextAttemptAt = message.Attempts >= MaxAttempts ? now.AddYears(100) : now + backoff;
                LogDeliveryFailure(logger, message.MessageType, message.Recipient, message.Attempts, e.Message);
            }
        }

        await transaction.CommitAsync(cancellationToken);
        return batch.Count;
    }

    /// <summary>
    /// ADR-040: a delivered package keeps the list of its attachments but not their files; the home's encrypted copy
    /// stays with the traveller. Null when the payload has no attachment content.
    /// </summary>
    public static string? WithoutAttachmentContent(string payloadJson)
    {
        if (!payloadJson.Contains("\"contentBase64\":\"", StringComparison.Ordinal))
        {
            return null;
        }

        var node = System.Text.Json.Nodes.JsonNode.Parse(payloadJson);
        if (node?["attachments"] is not System.Text.Json.Nodes.JsonArray files)
        {
            return null;
        }

        foreach (var file in files.OfType<System.Text.Json.Nodes.JsonObject>())
        {
            file["contentBase64"] = null;
        }

        return node.ToJsonString();
    }

    private async Task DeliverAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        using var document = JsonDocument.Parse(message.PayloadJson);
        var payload = document.RootElement.Clone();
        if (message.Recipient == OutboxMessage.LocalRecipient)
        {
            var result = await dispatcher.DispatchAsync(
                new IncomingMessage(message.Id.ToString("N"), OutboxMessage.LocalRecipient, message.MessageType, message.Purpose, message.CorrelationId, payload),
                cancellationToken);
            if (result is not (DispatchResult.Applied or DispatchResult.AlreadyApplied))
            {
                throw new InvalidOperationException($"Local dispatch of {message.MessageType} returned {result}.");
            }

            return;
        }

        var envelope = signer.Sign(
            message.Recipient,
            new FederationMessage(message.MessageType, message.Purpose, message.CorrelationId, payload),
            messageId: $"{selfDeploymentId}-{message.Id:N}");
        await transport.SendAsync(message.Recipient, envelope, cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Outbox relay pass failed")]
    private static partial void LogRelayFailure(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Delivery of {MessageType} to {Recipient} failed (attempt {Attempts}): {Error}")]
    private static partial void LogDeliveryFailure(ILogger logger, string messageType, string recipient, int attempts, string error);
}
