using NHibernate;
using Vnti.Core.Domain.Enums;

namespace Vnti.Infra.Services.Search;

/// <summary>Field types of an index mapping.</summary>
public enum SearchFieldType
{
    Keyword,
    Text,
    Date,
    Boolean,
    Number,
}

/// <summary>
/// How one searchable entity becomes a search document (ADR-045, as AMAN's IElasticSearchSyncStrategy). The strategy
/// is the only place that decides which fields leave PostgreSQL: protected (encrypted) fields, answers and documents
/// never do; keyed lookups (HMAC) may, so an exact search still works without the clear value.
/// </summary>
public interface ISearchSyncStrategy
{
    /// <summary>Entity class name, as the NHibernate listener records it.</summary>
    string EntityType { get; }

    StoreKind Store { get; }

    /// <summary>Last part of the index name: {prefix}-{country}-{Index}.</summary>
    string Index { get; }

    IReadOnlyDictionary<string, SearchFieldType> Fields { get; }

    /// <summary>The document for the entity, or null when it no longer exists (the index entry is then deleted).</summary>
    Task<IReadOnlyDictionary<string, object?>?> BuildAsync(ISession session, Guid id, CancellationToken cancellationToken);

    /// <summary>One page of ids in id order, for a full rebuild.</summary>
    Task<IReadOnlyList<Guid>> PageIdsAsync(ISession session, int offset, int size, CancellationToken cancellationToken);
}

/// <summary>Finds the strategy of an entity type (as AMAN's resolver: no strategy is an error, not a silent skip).</summary>
public sealed class SearchSyncStrategyResolver(IEnumerable<ISearchSyncStrategy> strategies)
{
    private readonly Dictionary<string, ISearchSyncStrategy> _byType = strategies.ToDictionary(s => s.EntityType, StringComparer.Ordinal);

    public IEnumerable<ISearchSyncStrategy> All => _byType.Values;

    public ISearchSyncStrategy For(string entityType) =>
        _byType.TryGetValue(entityType, out var strategy)
            ? strategy
            : throw new InvalidOperationException($"No search sync strategy for {entityType}.");
}
