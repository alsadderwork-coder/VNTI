using System.Data;
using NHibernate;
using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Audit;

namespace Vnti.Infra.Services.Audit;

/// <summary>
/// Appends to the store's audit chain. The chain head row is locked (SELECT ... FOR UPDATE) so
/// concurrent appends are serialised and every event links to exactly one predecessor.
/// Business changes append through the session overload so audit and change share one transaction;
/// the session-less overload is for events with no business change (denials, sign-in failures).
/// </summary>
public sealed class SvcAudit(ISessionFactory sessionFactory, StoreKind store, CountryCode? nodeCountry, TimeProvider timeProvider)
    : ISvcAudit
{
    private const int HeadId = 1;

    public async Task<AuditEvent> AppendAsync(AuditEntry entry, CancellationToken cancellationToken = default)
    {
        using var session = sessionFactory.OpenSession();
        using var transaction = session.BeginTransaction();
        var auditEvent = await AppendAsync(session, entry, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return auditEvent;
    }

    /// <summary>
    /// Appends inside the caller's transaction, so the audit record commits or rolls back with the
    /// business change it describes. The head row lock is held until that transaction ends.
    /// </summary>
    public async Task<AuditEvent> AppendAsync(ISession session, AuditEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(entry);
        if (store == StoreKind.Node && entry.CountryCode is null)
        {
            entry = entry with { CountryCode = nodeCountry!.Value.Value };
        }

        // Write the caller's pending changes first, so their row locks (including foreign key share locks)
        // are taken before the head lock and never while holding it. Taking the head lock last keeps one
        // lock order across transactions; without this, a pending insert flushed after the head lock
        // deadlocked with a transaction that held the referenced row and waited for the head.
        await session.FlushAsync(cancellationToken);

        var head = await session.GetAsync<AuditChainHead>(HeadId, LockMode.Upgrade, cancellationToken)
            ?? throw new InvalidOperationException("Audit chain head row is missing; run the store migrations.");

        var id = Guid.CreateVersion7();
        var sequence = head.LastSequence + 1;
        var occurredAt = AuditHasher.Normalise(timeProvider.GetUtcNow());
        var hash = AuditHasher.Compute(id, sequence, occurredAt, entry, head.LastHash);
        var auditEvent = AuditEvent.Create(id, sequence, occurredAt, entry, head.LastHash, hash);

        await session.SaveAsync(auditEvent, cancellationToken);
        head.LastSequence = sequence;
        head.LastHash = hash;
        await session.FlushAsync(cancellationToken);

        // A unit of work keeps its session across commits. Locking a row the session already holds does not read it again,
        // so a head kept here would miss the events another process appended after the commit. Forget it; the next append
        // reads it under its own lock.
        await session.EvictAsync(head, cancellationToken);
        return auditEvent;
    }

    public async Task<AuditChainVerification> VerifyAsync(CancellationToken cancellationToken = default)
    {
        const int pageSize = 500;
        using var session = sessionFactory.OpenStatelessSession();
        // One snapshot for the events and the head: an event appended in between would look like a broken chain.
        using var transaction = session.BeginTransaction(IsolationLevel.RepeatableRead);
        var expectedPrevious = AuditHasher.GenesisHash;
        long expectedSequence = 1;
        long checkedCount = 0;

        while (true)
        {
            var page = await session.Query<AuditEvent>()
                .Where(e => e.Sequence >= expectedSequence)
                .OrderBy(e => e.Sequence)
                .Take(pageSize)
                .ToListAsync(cancellationToken);

            foreach (var stored in page)
            {
                if (stored.Sequence != expectedSequence)
                {
                    return new(false, checkedCount, expectedSequence, "missing event");
                }

                if (stored.PreviousHash != expectedPrevious)
                {
                    return new(false, checkedCount, stored.Sequence, "previous hash does not match");
                }

                if (AuditHasher.Compute(stored) != stored.Hash)
                {
                    return new(false, checkedCount, stored.Sequence, "content does not match its hash");
                }

                expectedPrevious = stored.Hash;
                expectedSequence++;
                checkedCount++;
            }

            if (page.Count < pageSize)
            {
                break;
            }
        }

        var head = await session.GetAsync<AuditChainHead>(HeadId, cancellationToken);
        if (head is null || head.LastSequence != checkedCount || head.LastHash != expectedPrevious)
        {
            return new(false, checkedCount, checkedCount + 1, "chain head does not match the last event (tail removed or head altered)");
        }

        return new(true, checkedCount, null, null);
    }

    public async Task<AuditChainHeadView> GetHeadAsync(CancellationToken cancellationToken = default)
    {
        using var session = sessionFactory.OpenStatelessSession();
        var head = await session.GetAsync<AuditChainHead>(HeadId, cancellationToken)
            ?? throw new InvalidOperationException("Audit chain head row is missing; run the store migrations.");
        return new AuditChainHeadView(head.LastSequence, head.LastHash);
    }
}
