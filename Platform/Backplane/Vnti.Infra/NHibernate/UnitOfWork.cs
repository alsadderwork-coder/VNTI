using NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;

namespace Vnti.Infra.NHibernate;

/// <summary>
/// One session and one transaction per request or per message (ADR-010). The transaction opens on
/// first use; <see cref="CommitAsync"/> commits it and the next use opens a new one. Disposing an
/// uncommitted unit of work rolls it back. Business data, audit and outbox rows share the transaction.
/// Work registered with <see cref="AfterCommit"/> (cache removal, ADR-043) runs only once the commit succeeded.
/// </summary>
public sealed class UnitOfWork(ISessionFactory sessionFactory) : IDisposable
{
    private ISession? _session;
    private ITransaction? _transaction;
    private List<Func<CancellationToken, ValueTask>>? _afterCommit;

    public ISession Session
    {
        get
        {
            _session ??= sessionFactory.OpenSession();
            if (_transaction is null || !_transaction.IsActive)
            {
                _transaction?.Dispose();
                _transaction = _session.BeginTransaction();
            }

            return _session;
        }
    }

    /// <summary>
    /// Runs the action after the next successful commit, never after a rollback. Used to drop cached copies of what
    /// the transaction changed, so no reader can cache the old value again between the removal and the commit.
    /// </summary>
    public void AfterCommit(Func<CancellationToken, ValueTask> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        (_afterCommit ??= []).Add(action);
    }

    public async Task CommitAsync(CancellationToken cancellationToken = default)
    {
        if (_transaction is { IsActive: true })
        {
            await _transaction.CommitAsync(cancellationToken);
        }

        _transaction?.Dispose();
        _transaction = null;
        if (_afterCommit is { Count: > 0 } actions)
        {
            _afterCommit = null;
            foreach (var action in actions)
            {
                await action(CancellationToken.None);
            }
        }
    }

    public void Dispose()
    {
        if (_transaction is { IsActive: true })
        {
            _transaction.Rollback();
        }

        _transaction?.Dispose();
        _session?.Dispose();
    }
}
