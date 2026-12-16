using System.Text.Json;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NHibernate;
using Vnti.Core.Domain.Messaging;
using Vnti.Contracts.Federation;
using Vnti.Infra.Messaging;

namespace Vnti.Api.Common.Federation;

/// <summary>
/// Delivers committed outbox rows (ADR-011): local messages to the in-process dispatcher, peer
/// messages as signed envelopes. Rows are claimed with FOR UPDATE SKIP LOCKED, so several replicas
/// can run the relay. Failures back off exponentially up to five minutes; delivery is at least once
/// and receivers de-duplicate by stable message id. With Kafka on (ADR-043) local messages are produced to the
/// deployment's local topic instead, the whole batch at once, and the Kafka consumer applies them.
/// </summary>
public sealed partial class OutboxRelay(
    IReadOnlyList<ISessionFactory> stores,
    MessageDispatcher dispatcher,
    IFederationTransport transport,
    EnvelopeSigner signer,
    FederationOptions options,
    string selfDeploymentId,
    TimeProvider timeProvider,
    ILogger<OutboxRelay> logger,
    Vnti.Api.Common.Messaging.KafkaLocalPublisher? kafka = null) : BackgroundService
{
    private const int BatchSize = 20;
    private const int MaxAttempts = 50;

    /// <summary>Below Kafka's default 1 MB message limit; a larger local message is applied in process instead.</summary>
    private const int MaxKafkaPayloadChars = 900_000;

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

        // Kafka: produce every local message of the batch concurrently; the producer batches them on the wire.
        var produced = kafka is null
            ? new Dictionary<Guid, Task>()
            : batch.Where(m => m.Recipient == OutboxMessage.LocalRecipient && m.PayloadJson.Length <= MaxKafkaPayloadChars).ToDictionary(m => m.Id, m => kafka.PublishAsync(
                new Vnti.Api.Common.Messaging.LocalMessageV1(m.Id.ToString("N"), m.MessageType, m.Purpose, m.CorrelationId, m.PayloadJson), cancellationToken));

        foreach (var message in batch)
        {
            var now = timeProvider.GetUtcNow();
            try
            {
                if (produced.TryGetValue(message.Id, out var production))
                {
                    await production;
                }
                else
                {
                    await DeliverAsync(message, cancellationToken);
                }

                message.DispatchedAt = now;
                message.LastError = null;
                if (WithoutAttachmentContent(message.PayloadJson) is { } stripped)
                {
                    message.ReplacePayload(stripped);
                }
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                Fail(message, e.Message, now);
            }
        }

        await transaction.CommitAsync(cancellationToken);
        return batch.Count;
    }

    private void Fail(OutboxMessage message, string error, DateTimeOffset now)
    {
        message.Attempts++;
        message.LastError = error.Length > 1000 ? error[..1000] : error;
        message.NextAttemptAt = message.Attempts >= MaxAttempts ? now.AddYears(100) : now + Backoff(message.Attempts);
        LogDeliveryFailure(logger, message.MessageType, message.Recipient, message.Attempts, error);
    }

    private static TimeSpan Backoff(int attempts) => TimeSpan.FromSeconds(Math.Min(300, Math.Pow(2, Math.Min(attempts, 9))));

    /// <summary>
    /// ADR-043: a local message the Kafka consumer could not apply goes back to its outbox row, which the relay produces
    /// again after the usual backoff (and parks after the attempt limit). The id is unique across this host's stores.
    /// </summary>
    public async Task ReturnToOutboxAsync(Guid messageId, string error, CancellationToken cancellationToken)
    {
        foreach (var store in stores)
        {
            using var session = store.OpenSession();
            using var transaction = session.BeginTransaction();
            var message = await session.GetAsync<OutboxMessage>(messageId, NHibernate.LockMode.Upgrade, cancellationToken);
            if (message is null)
            {
                continue;
            }

            message.DispatchedAt = null;
            Fail(message, error, timeProvider.GetUtcNow());
            await transaction.CommitAsync(cancellationToken);
            return;
        }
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
