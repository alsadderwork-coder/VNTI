using NHibernate;
using NHibernate.Linq;
using Vnti.Application.Audit;
using Vnti.Domain.Audit;
using Vnti.Domain.Shared;

namespace Vnti.Infrastructure.Audit;

/// <summary>
/// Appends to the store's audit chain. The chain head row is locked (SELECT ... FOR UPDATE) so
/// concurrent appends are serialised and every event links to exactly one predecessor.
/// M0b scope: each append runs in its own session and transaction. Joining a business unit of work
/// comes with the first module that writes business data (M1).
/// </summary>
public sealed class NHibernateAuditTrail(ISessionFactory sessionFactory, StoreKind store, CountryCode? nodeCountry, TimeProvider timeProvider)
    : IAuditTrail, IAuditChainVerifier, IAuditQueries
{
    private const int HeadId = 1;

    public async Task<AuditEvent> AppendAsync(AuditEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (store == StoreKind.Node && entry.CountryCode is null)
        {
            entry = entry with { CountryCode = nodeCountry!.Value.Value };
        }

        using var session = sessionFactory.OpenSession();
        using var transaction = session.BeginTransaction();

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
        await transaction.CommitAsync(cancellationToken);
        return auditEvent;
    }

    public async Task<AuditChainVerification> VerifyAsync(CancellationToken cancellationToken = default)
    {
        const int pageSize = 500;
        using var session = sessionFactory.OpenStatelessSession();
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
