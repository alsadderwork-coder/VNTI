using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Infra.Messaging;
using Vnti.Infra.NHibernate;
using Vnti.Infra.Services.Search;

namespace Vnti.Infra.EventHandlers;

/// <summary>
/// Applies one search change (ADR-045, as AMAN's ElasticSearchSyncHandler): reads the entity again in this store's
/// transaction and writes or removes its index document. A failure throws, so the outbox retries the message; with the
/// sync switched off, a message queued earlier is acknowledged and dropped (as AMAN's processor skips it).
/// </summary>
public sealed class SearchSyncHandler(StoreKind store, UnitOfWork unitOfWork, SvcSearchIndex index, SearchSyncStrategyResolver strategies) : IMessageHandler
{
    public string MessageType => SearchSync.MessageType(store);

    public string Purpose => SearchSync.Purpose;

    public StoreKind Store => store;

    public bool AcceptsFrom(string sender) => sender == OutboxMessage.LocalRecipient;

    public async Task HandleAsync(IncomingMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (!index.Enabled)
        {
            return;
        }

        var change = message.Read<SearchSyncV1>();
        var strategy = strategies.For(change.EntityType);
        var document = change.Deleted ? null : await strategy.BuildAsync(unitOfWork.Session, change.EntityId, cancellationToken);
        if (document is null)
        {
            await index.DeleteAsync(strategy, change.EntityId, cancellationToken);
        }
        else
        {
            await index.IndexAsync(strategy, change.EntityId, document, cancellationToken);
        }
    }
}
