namespace Vnti.Core.Domain.Contracts;

/// <summary>
/// An entity whose changes are copied to the country's search index (ADR-045, as AMAN's IElasticSearchable). The NHibernate
/// listener records inserts, updates and deletes; a search strategy decides which fields the indexed document carries.
/// PostgreSQL stays the source of truth: the index can be dropped and rebuilt from it at any time.
/// </summary>
public interface ISearchable
{
    Guid Id { get; }
}
