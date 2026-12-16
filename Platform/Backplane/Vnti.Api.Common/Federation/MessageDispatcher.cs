using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Infra.Messaging;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Services.Audit;

namespace Vnti.Api.Common.Federation;

public enum DispatchResult
{
    Applied,
    AlreadyApplied,
    NoHandler,
    SenderNotAllowed,
    PurposeMismatch,
}

/// <summary>
/// Applies one message exactly once per store: the inbox row and the handler's writes share one
/// transaction, keyed by sender and stable message id. Used by the federation endpoint and the relay.
/// </summary>
public sealed partial class MessageDispatcher(IServiceScopeFactory scopes, ILogger<MessageDispatcher> logger)
{
    public const string VaultStoreKey = "vault";

    public async Task<DispatchResult> DispatchAsync(IncomingMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        using var scope = scopes.CreateScope();
        var services = scope.ServiceProvider;
        var handler = services.GetServices<IMessageHandler>().FirstOrDefault(h => h.MessageType == message.MessageType);
        if (handler is null)
        {
            LogNoHandler(logger, message.MessageType, message.Sender);
            return DispatchResult.NoHandler;
        }

        if (!handler.AcceptsFrom(message.Sender))
        {
            await AuditRejectionAsync(services, handler.Store, message, "sender not allowed for this message type", cancellationToken);
            return DispatchResult.SenderNotAllowed;
        }

        if (handler.Purpose != message.Purpose)
        {
            await AuditRejectionAsync(services, handler.Store, message, $"purpose '{message.Purpose}' does not match '{handler.Purpose}'", cancellationToken);
            return DispatchResult.PurposeMismatch;
        }

        var unitOfWork = UnitOfWorkFor(services, handler.Store);
        var inboxId = $"{message.Sender}|{message.MessageId}";
        if (await unitOfWork.Session.GetAsync<InboxMessage>(inboxId, cancellationToken) is not null)
        {
            return DispatchResult.AlreadyApplied;
        }

        await unitOfWork.Session.SaveAsync(InboxMessage.Create(inboxId, message.MessageType, services.GetRequiredService<TimeProvider>().GetUtcNow()), cancellationToken);
        await handler.HandleAsync(message, cancellationToken);
        await unitOfWork.CommitAsync(cancellationToken);
        LogApplied(logger, message.MessageType, message.Sender, message.CorrelationId);
        return DispatchResult.Applied;
    }

    public static UnitOfWork UnitOfWorkFor(IServiceProvider services, StoreKind store) =>
        store == StoreKind.Vault
            ? services.GetRequiredKeyedService<UnitOfWork>(VaultStoreKey)
            : services.GetRequiredService<UnitOfWork>();

    private static async Task AuditRejectionAsync(IServiceProvider services, StoreKind store, IncomingMessage message, string reason, CancellationToken cancellationToken)
    {
        var audit = store == StoreKind.Vault
            ? services.GetRequiredKeyedService<SvcAudit>(VaultStoreKey)
            : services.GetRequiredService<SvcAudit>();
        await audit.AppendAsync(
            new AuditEntry(message.Sender, "federation.message.rejected", AuditOutcomes.Denied, TargetType: message.MessageType, TargetId: message.MessageId, Reason: reason, Purpose: message.Purpose, CorrelationId: message.CorrelationId),
            cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "No handler for {MessageType} from {Sender}")]
    private static partial void LogNoHandler(ILogger logger, string messageType, string sender);

    [LoggerMessage(Level = LogLevel.Information, Message = "Applied {MessageType} from {Sender} (correlation {CorrelationId})")]
    private static partial void LogApplied(ILogger logger, string messageType, string sender, string correlationId);
}
