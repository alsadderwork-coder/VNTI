using NHibernate;

namespace Vnti.Infra.Persistence;

/// <summary>
/// One session and one transaction per request or per message (ADR-010). The transaction opens on
/// first use; <see cref="CommitAsync"/> commits it and the next use opens a new one. Disposing an
/// uncommitted unit of work rolls it back. Business data, audit and outbox rows share the transaction.
/// </summary>
public sealed class UnitOfWork(ISessionFactory sessionFactory) : IDisposable
{
    private ISession? _session;
    private ITransaction? _transaction;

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

    public async Task CommitAsync(CancellationToken cancellationToken = default)
    {
        if (_transaction is { IsActive: true })
        {
            await _transaction.CommitAsync(cancellationToken);
        }

        _transaction?.Dispose();
        _transaction = null;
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
