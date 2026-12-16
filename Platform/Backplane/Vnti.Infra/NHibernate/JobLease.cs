using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;

namespace Vnti.Infra.NHibernate;

/// <summary>
/// A cluster-wide lease for a scheduled pass, held as a PostgreSQL transaction-level advisory lock
/// (pg_try_advisory_xact_lock) on a session of its own. Only one replica runs a pass at a time; the
/// others skip it and try again on their next tick. The lock is released when the lease is disposed or
/// when the holder's connection dies, so a crashed replica never blocks the job.
/// </summary>
public sealed class JobLease : IAsyncDisposable
{
    private readonly ISession _session;
    private readonly ITransaction _transaction;

    private JobLease(ISession session, ITransaction transaction)
    {
        _session = session;
        _transaction = transaction;
    }

    /// <summary>The 64-bit advisory lock key of a job name (first 8 bytes of its SHA-256).</summary>
    public static long KeyOf(string job) => BinaryPrimitives.ReadInt64BigEndian(SHA256.HashData(Encoding.UTF8.GetBytes("vnti-job:" + job)));

    /// <summary>Returns the lease, or null when another replica holds it.</summary>
    public static async Task<JobLease?> TryAcquireAsync(ISessionFactory store, string job, CancellationToken cancellationToken)
    {
        var session = store.OpenSession();
        ITransaction? transaction = null;
        try
        {
            transaction = session.BeginTransaction();
            var acquired = await session.CreateSQLQuery("SELECT pg_try_advisory_xact_lock(:key)")
                .SetParameter("key", KeyOf(job))
                .UniqueResultAsync<bool>(cancellationToken);
            if (acquired)
            {
                return new JobLease(session, transaction);
            }

            await transaction.RollbackAsync(cancellationToken);
        }
        catch
        {
            transaction?.Dispose();
            session.Dispose();
            throw;
        }

        transaction.Dispose();
        session.Dispose();
        return null;
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            await _transaction.RollbackAsync();
        }
        finally
        {
            _transaction.Dispose();
            _session.Dispose();
        }
    }
}
