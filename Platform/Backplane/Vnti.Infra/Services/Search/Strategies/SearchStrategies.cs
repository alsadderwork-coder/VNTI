using NHibernate;
using NHibernate.Linq;
using Vnti.Core.Domain.Contracts;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;

namespace Vnti.Infra.Services.Search.Strategies;

/// <summary>Shared paging and loading for the entity strategies.</summary>
public abstract class SearchStrategy<T> : ISearchSyncStrategy where T : class, ISearchable
{
    public string EntityType => typeof(T).Name;

    public abstract StoreKind Store { get; }

    public abstract string Index { get; }

    public abstract IReadOnlyDictionary<string, SearchFieldType> Fields { get; }

    public async Task<IReadOnlyDictionary<string, object?>?> BuildAsync(ISession session, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        var entity = await session.GetAsync<T>(id, cancellationToken);
        return entity is null ? null : Document(entity);
    }

    public async Task<IReadOnlyList<Guid>> PageIdsAsync(ISession session, int offset, int size, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        return await session.Query<T>().OrderBy(e => e.Id).Select(e => e.Id).Skip(offset).Take(size).ToListAsync(cancellationToken);
    }

    protected abstract IReadOnlyDictionary<string, object?> Document(T entity);
}

/// <summary>Node store: a destination application (case). No applicant name, package, answers or documents.</summary>
public sealed class CaseSearchStrategy : SearchStrategy<DestinationApplication>
{
    public override StoreKind Store => StoreKind.Node;

    public override string Index => "cases";

    public override IReadOnlyDictionary<string, SearchFieldType> Fields { get; } = new Dictionary<string, SearchFieldType>
    {
        ["applicationNumber"] = SearchFieldType.Keyword,
        ["status"] = SearchFieldType.Keyword,
        ["productCode"] = SearchFieldType.Keyword,
        ["productVersion"] = SearchFieldType.Number,
        ["nationality"] = SearchFieldType.Keyword,
        ["homeDeployment"] = SearchFieldType.Keyword,
        ["documentNumberLookup"] = SearchFieldType.Keyword,
        ["expedited"] = SearchFieldType.Boolean,
        ["priority"] = SearchFieldType.Boolean,
        ["legalHold"] = SearchFieldType.Boolean,
        ["receivedAt"] = SearchFieldType.Date,
        ["updatedAt"] = SearchFieldType.Date,
        ["decidedAt"] = SearchFieldType.Date,
        ["decisionDueAt"] = SearchFieldType.Date,
    };

    protected override IReadOnlyDictionary<string, object?> Document(DestinationApplication entity) => new Dictionary<string, object?>
    {
        ["id"] = entity.Id,
        ["applicationNumber"] = entity.ApplicationNumber,
        ["status"] = entity.Status.ToString(),
        ["productCode"] = entity.ProductCode,
        ["productVersion"] = entity.ProductVersionNumber,
        ["nationality"] = entity.Nationality,
        ["homeDeployment"] = entity.HomeDeployment,
        ["documentNumberLookup"] = entity.DocumentNumberLookup,
        ["expedited"] = entity.Expedited,
        ["priority"] = entity.Priority,
        ["legalHold"] = entity.LegalHold,
        ["receivedAt"] = entity.ReceivedAt,
        ["updatedAt"] = entity.UpdatedAt,
        ["decidedAt"] = entity.DecidedAt,
        ["decisionDueAt"] = entity.DecisionDueAt,
    };
}

/// <summary>Node store: an issued authorisation. No credential, no clear document number.</summary>
public sealed class AuthorisationSearchStrategy : SearchStrategy<Authorisation>
{
    public override StoreKind Store => StoreKind.Node;

    public override string Index => "authorisations";

    public override IReadOnlyDictionary<string, SearchFieldType> Fields { get; } = new Dictionary<string, SearchFieldType>
    {
        ["authorisationNumber"] = SearchFieldType.Keyword,
        ["applicationId"] = SearchFieldType.Keyword,
        ["productCode"] = SearchFieldType.Keyword,
        ["status"] = SearchFieldType.Keyword,
        ["documentType"] = SearchFieldType.Keyword,
        ["documentIssuingCountry"] = SearchFieldType.Keyword,
        ["documentNumberLookup"] = SearchFieldType.Keyword,
        ["fastTrack"] = SearchFieldType.Boolean,
        ["partiallyVerified"] = SearchFieldType.Boolean,
        ["validFrom"] = SearchFieldType.Date,
        ["validUntil"] = SearchFieldType.Date,
        ["issuedAt"] = SearchFieldType.Date,
    };

    protected override IReadOnlyDictionary<string, object?> Document(Authorisation entity) => new Dictionary<string, object?>
    {
        ["id"] = entity.Id,
        ["authorisationNumber"] = entity.AuthorisationNumber,
        ["applicationId"] = entity.ApplicationId,
        ["productCode"] = entity.ProductCode,
        ["status"] = entity.Status.ToString(),
        ["documentType"] = entity.DocumentType,
        ["documentIssuingCountry"] = entity.DocumentIssuingCountry,
        ["documentNumberLookup"] = entity.DocumentNumberLookup,
        ["fastTrack"] = entity.FastTrack,
        ["partiallyVerified"] = entity.PartiallyVerified,
        ["validFrom"] = entity.ValidFrom,
        ["validUntil"] = entity.ValidUntil,
        ["issuedAt"] = entity.IssuedAt,
    };
}

/// <summary>Vault store (citizen profiles, home service): no name, date of birth or employer; its own index, so
/// the split between citizen profiles and foreign case data holds in search as in the databases.</summary>
public sealed class ProfileSearchStrategy : SearchStrategy<Traveller>
{
    public override StoreKind Store => StoreKind.Vault;

    public override string Index => "profiles";

    public override IReadOnlyDictionary<string, SearchFieldType> Fields { get; } = new Dictionary<string, SearchFieldType>
    {
        ["status"] = SearchFieldType.Keyword,
        ["nationality"] = SearchFieldType.Keyword,
        ["vettingBasis"] = SearchFieldType.Keyword,
        ["identityLookup"] = SearchFieldType.Keyword,
        ["preferredLanguage"] = SearchFieldType.Keyword,
        ["createdAt"] = SearchFieldType.Date,
        ["updatedAt"] = SearchFieldType.Date,
    };

    protected override IReadOnlyDictionary<string, object?> Document(Traveller entity) => new Dictionary<string, object?>
    {
        ["id"] = entity.Id,
        ["status"] = entity.Status.ToString(),
        ["nationality"] = entity.Nationality,
        ["vettingBasis"] = entity.VettingBasis,
        ["identityLookup"] = entity.IdentityLookup,
        ["preferredLanguage"] = entity.PreferredLanguage,
        ["createdAt"] = entity.CreatedAt,
        ["updatedAt"] = entity.UpdatedAt,
    };
}
