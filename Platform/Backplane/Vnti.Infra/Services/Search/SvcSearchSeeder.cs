using NHibernate;
using Vnti.Core.Domain.Enums;

namespace Vnti.Infra.Services.Search;

/// <summary>
/// Rebuilds a store's search indices from PostgreSQL (ADR-045, as AMAN's SvcElasticSearchSeeder): after switching the
/// sync on for a store that already has data, after a mapping change, or when an index was lost.
/// </summary>
public sealed class SvcSearchSeeder(SvcSearchIndex index, SearchSyncStrategyResolver strategies)
{
    public const int PageSize = 500;

    /// <summary>Drops and refills every index of the store; returns documents indexed per index.</summary>
    public async Task<IReadOnlyDictionary<string, int>> ReindexAsync(ISessionFactory sessionFactory, StoreKind store, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sessionFactory);
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var strategy in strategies.All.Where(s => s.Store == store))
        {
            await index.DropAsync(strategy, cancellationToken);
            var total = 0;
            for (var offset = 0; ; offset += PageSize)
            {
                // A fresh read-only session per page keeps the first-level cache small.
                using var session = sessionFactory.OpenSession();
                session.DefaultReadOnly = true;
                var ids = await strategy.PageIdsAsync(session, offset, PageSize, cancellationToken);
                if (ids.Count == 0)
                {
                    break;
                }

                var documents = new List<IReadOnlyDictionary<string, object?>>(ids.Count);
                foreach (var id in ids)
                {
                    if (await strategy.BuildAsync(session, id, cancellationToken) is { } document)
                    {
                        documents.Add(document);
                    }
                }

                await index.BulkIndexAsync(strategy, documents, cancellationToken);
                total += documents.Count;
                if (ids.Count < PageSize)
                {
                    break;
                }
            }

            counts[index.IndexName(strategy)] = total;
        }

        return counts;
    }
}
