using System.Runtime.CompilerServices;
using global::NHibernate;
using global::NHibernate.Event;
using Vnti.Core.Domain.Contracts;
using Vnti.Core.Domain.Enums;

namespace Vnti.Infra.NHibernate.Interceptors;

/// <summary>One recorded change of a searchable entity, sent to the search sync after commit (ADR-045).</summary>
public sealed record SearchChange(string EntityType, Guid EntityId, bool Deleted);

/// <summary>
/// As AMAN's PostUpsertListener: records inserts, updates and deletes of <see cref="ISearchable"/> entities during
/// a flush. <see cref="UnitOfWork.CommitAsync"/> turns them into local outbox messages in the same transaction, so the
/// index follows only committed data and a failed index call is retried from the outbox, never lost.
/// Registered only when OpenSearch:IsEnabled is on.
/// </summary>
public sealed class SearchSyncListener(StoreKind store) : IPostInsertEventListener, IPostUpdateEventListener, IPostDeleteEventListener
{
    private static readonly ConditionalWeakTable<object, Dictionary<(string, Guid), SearchChange>> Pending = new();
    private static readonly ConditionalWeakTable<ISessionFactory, StoreBox> Factories = new();

    public StoreKind Store { get; } = store;

    /// <summary>Registers the listener on a configuration about to build the store's session factory.</summary>
    public static void Register(global::NHibernate.Cfg.Configuration configuration, StoreKind store)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var listener = new SearchSyncListener(store);
        // Typed arrays: NHibernate casts the array to the listener type of each event.
        configuration.AppendListeners(ListenerType.PostInsert, new IPostInsertEventListener[] { listener });
        configuration.AppendListeners(ListenerType.PostUpdate, new IPostUpdateEventListener[] { listener });
        configuration.AppendListeners(ListenerType.PostDelete, new IPostDeleteEventListener[] { listener });
    }

    /// <summary>Marks a session factory whose sessions record search changes.</summary>
    public static void MarkEnabled(ISessionFactory factory, StoreKind store) => Factories.AddOrUpdate(factory, new StoreBox(store));

    /// <summary>The store whose factory records search changes, or null when search sync is off for it.</summary>
    public static StoreKind? EnabledStore(ISessionFactory factory) => Factories.TryGetValue(factory, out var box) ? box.Store : null;

    /// <summary>Removes and returns the changes recorded in this session since the last call.</summary>
    public static IReadOnlyList<SearchChange> Take(ISession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var key = session.GetSessionImplementation();
        if (!Pending.TryGetValue(key, out var changes) || changes.Count == 0)
        {
            return [];
        }

        var list = changes.Values.ToList();
        changes.Clear();
        return list;
    }

    public void OnPostInsert(PostInsertEvent @event) => Record(@event?.Session, @event?.Entity, false);

    public Task OnPostInsertAsync(PostInsertEvent @event, CancellationToken cancellationToken)
    {
        OnPostInsert(@event);
        return Task.CompletedTask;
    }

    public void OnPostUpdate(PostUpdateEvent @event) => Record(@event?.Session, @event?.Entity, false);

    public Task OnPostUpdateAsync(PostUpdateEvent @event, CancellationToken cancellationToken)
    {
        OnPostUpdate(@event);
        return Task.CompletedTask;
    }

    public void OnPostDelete(PostDeleteEvent @event) => Record(@event?.Session, @event?.Entity, true);

    public Task OnPostDeleteAsync(PostDeleteEvent @event, CancellationToken cancellationToken)
    {
        OnPostDelete(@event);
        return Task.CompletedTask;
    }

    private static void Record(object? session, object? entity, bool deleted)
    {
        if (session is null || entity is not ISearchable searchable)
        {
            return;
        }

        var type = global::NHibernate.Proxy.NHibernateProxyHelper.GetClassWithoutInitializingProxy(entity).Name;
        var changes = Pending.GetOrCreateValue(session);
        changes[(type, searchable.Id)] = new SearchChange(type, searchable.Id, deleted);
    }

    private sealed record StoreBox(StoreKind Store);
}
