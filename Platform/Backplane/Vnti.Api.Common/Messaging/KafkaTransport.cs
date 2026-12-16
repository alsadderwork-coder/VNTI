using System.Text.Json;
using Confluent.Kafka;
using MassTransit;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Vnti.Api.Common.Federation;
using Vnti.Infra.Messaging;

namespace Vnti.Api.Common.Messaging;

/// <summary>
/// Kafka settings (ADR-043), with AMAN's key names (Aman.Di KafkaSettings) plus topic sizing and SASL for production.
/// Off unless <see cref="Enabled"/>; then local outbox messages travel through Kafka instead of the in-process call.
/// </summary>
public sealed class KafkaSettings
{
    public const string Section = "Kafka";

    public bool Enabled { get; init; }

    public string BootstrapServers { get; init; } = "localhost:9092";

    public string GroupId { get; init; } = "vnti";

    public string TopicPrefix { get; init; } = "vnti";

    /// <summary>Attempts in the consumer before the message goes back to the outbox for a later, backed-off retry.</summary>
    public int RetryCount { get; init; } = 3;

    public int RetryBaseDelaySeconds { get; init; } = 1;

    /// <summary>Messages handled at once per replica; messages of one application (same key) stay in order.</summary>
    public int ConcurrencyLimit { get; init; } = 8;

    /// <summary>Partitions of the local topic, created if missing: the upper bound of consumers across replicas.</summary>
    public int Partitions { get; init; } = 12;

    public short ReplicationFactor { get; init; } = 1;

    public string? SaslUsername { get; init; }

    public string? SaslPassword { get; init; }

    /// <summary>PLAIN, SCRAM-SHA-256 or SCRAM-SHA-512; used with TLS (SASL_SSL) when a user name is set.</summary>
    public string SaslMechanism { get; init; } = "SCRAM-SHA-512";

    /// <summary>Kafka topic names allow letters, digits, '.', '_' and '-' only.</summary>
    public string LocalTopic(string deploymentId) => $"{TopicPrefix}.{Safe(deploymentId)}.local";

    public string ConsumerGroup(string deploymentId) => $"{GroupId}.{Safe(deploymentId)}";

    private static string Safe(string value) => new(value.Select(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-' ? c : '-').ToArray());
}

/// <summary>
/// One local outbox message on the Kafka topic. The id is the outbox row id, the same one the in-process path uses,
/// so the inbox de-duplicates across both paths and Kafka can be switched on or off with messages in flight.
/// </summary>
public sealed record LocalMessageV1(string MessageId, string MessageType, string Purpose, string CorrelationId, string PayloadJson);

/// <summary>
/// Produces local outbox messages to Kafka, keyed by correlation id so one application's messages keep their order.
/// The producer is resolved on first use: it exists only once the bus has started, after the relay was built. A
/// message produced before that fails like any delivery and the relay retries it after its backoff.
/// </summary>
public sealed class KafkaLocalPublisher(IServiceProvider services)
{
    private ITopicProducer<string, LocalMessageV1>? producer;

    public Task PublishAsync(LocalMessageV1 message, CancellationToken cancellationToken)
    {
        producer ??= services.GetRequiredService<ITopicProducer<string, LocalMessageV1>>();
        return producer.Produce(message.CorrelationId, message, cancellationToken);
    }
}

/// <summary>
/// Applies a local message from Kafka through the same dispatcher (and inbox) as the in-process path. After the last
/// retry the message goes back to its outbox row with the relay's backoff, so a failing handler never blocks the
/// partition and nothing is lost; the relay parks it after its own attempt limit as before.
/// </summary>
public sealed partial class LocalMessageConsumer(MessageDispatcher dispatcher, OutboxRelay relay, KafkaSettings settings, ILogger<LocalMessageConsumer> logger)
    : IConsumer<LocalMessageV1>
{
    public async Task Consume(ConsumeContext<LocalMessageV1> context)
    {
        var message = context.Message;
        try
        {
            using var document = JsonDocument.Parse(message.PayloadJson);
            var result = await dispatcher.DispatchAsync(
                new IncomingMessage(message.MessageId, Vnti.Core.Domain.Messaging.OutboxMessage.LocalRecipient, message.MessageType, message.Purpose, message.CorrelationId, document.RootElement.Clone()),
                context.CancellationToken);
            if (result is not (DispatchResult.Applied or DispatchResult.AlreadyApplied))
            {
                throw new InvalidOperationException($"Local dispatch of {message.MessageType} returned {result}.");
            }
        }
        catch (Exception e) when (e is not OperationCanceledException && context.GetRetryAttempt() >= settings.RetryCount)
        {
            LogHandedBack(logger, message.MessageType, message.MessageId, e.Message);
            await relay.ReturnToOutboxAsync(Guid.ParseExact(message.MessageId, "N"), e.Message, context.CancellationToken);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Kafka delivery of {MessageType} {MessageId} failed after the last retry; returned to the outbox: {Error}")]
    private static partial void LogHandedBack(ILogger logger, string messageType, string messageId, string error);
}

public static class KafkaTransportRegistration
{
    /// <summary>
    /// ADR-043. Registers MassTransit 8 with an in-memory bus that only hosts the Kafka rider (as in AMAN), one
    /// idempotent producer and one consumer group per deployment. Nothing is registered when Kafka is off.
    /// </summary>
    public static IServiceCollection AddVntiKafka(this IServiceCollection services, IConfiguration configuration, string deploymentId)
    {
        var settings = configuration.GetSection(KafkaSettings.Section).Get<KafkaSettings>() ?? new KafkaSettings();
        services.AddSingleton(settings);
        if (!settings.Enabled)
        {
            return services;
        }

        var topic = settings.LocalTopic(deploymentId);
        services.AddSingleton<KafkaLocalPublisher>();
        services.AddMassTransit(bus =>
        {
            bus.UsingInMemory();
            bus.AddRider(rider =>
            {
                rider.AddConsumer<LocalMessageConsumer>();
                rider.AddProducer<string, LocalMessageV1>(topic, new ProducerConfig
                {
                    // Idempotence implies acks=all and ordered retries: no duplicate or lost message on a broker failover.
                    EnableIdempotence = true,
                    LingerMs = 2,
                    CompressionType = CompressionType.Lz4,
                });
                rider.UsingKafka((context, kafka) =>
                {
                    kafka.ClientId = $"vnti-{deploymentId.Replace(':', '-')}";
                    kafka.Host(settings.BootstrapServers, host =>
                    {
                        if (!string.IsNullOrWhiteSpace(settings.SaslUsername))
                        {
                            host.UseSasl(sasl =>
                            {
                                sasl.Mechanism = Enum.Parse<SaslMechanism>(settings.SaslMechanism.Replace("-", string.Empty, StringComparison.Ordinal), ignoreCase: true);
                                sasl.Username = settings.SaslUsername;
                                sasl.Password = settings.SaslPassword;
                                sasl.SecurityProtocol = SecurityProtocol.SaslSsl;
                            });
                        }
                    });
                    kafka.TopicEndpoint<string, LocalMessageV1>(topic, settings.ConsumerGroup(deploymentId), endpoint =>
                    {
                        endpoint.AutoOffsetReset = AutoOffsetReset.Earliest;
                        endpoint.ConcurrentMessageLimit = settings.ConcurrencyLimit;
                        endpoint.CreateIfMissing(t =>
                        {
                            t.NumPartitions = checked((ushort)settings.Partitions);
                            t.ReplicationFactor = settings.ReplicationFactor;
                        });
                        endpoint.UseMessageRetry(r => r.Exponential(
                            settings.RetryCount,
                            TimeSpan.FromSeconds(settings.RetryBaseDelaySeconds),
                            TimeSpan.FromSeconds(settings.RetryBaseDelaySeconds * 30),
                            TimeSpan.FromSeconds(settings.RetryBaseDelaySeconds)));
                        endpoint.ConfigureConsumer<LocalMessageConsumer>(context);
                    });
                });
            });
        });
        return services;
    }
}
