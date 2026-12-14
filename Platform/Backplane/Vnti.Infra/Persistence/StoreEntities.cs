using Vnti.Core.Domain.Audit;
using Vnti.Core.Domain.Shared;

namespace Vnti.Infra.Persistence;

/// <summary>
/// The explicit list of mapped entity types per store (ADR-010). Convention automapping applies to
/// these types only, never to whole assemblies. Adding an entity here requires a SQL migration and
/// an updated mapping snapshot in the same pull request.
/// </summary>
public static class StoreEntities
{
    private static readonly Type[] Common = [typeof(AuditEvent), typeof(AuditChainHead)];

    public static IReadOnlyList<Type> For(StoreKind store) => store switch
    {
        StoreKind.Hub => Common,
        StoreKind.Vault => Common,
        StoreKind.Node => Common,
        _ => throw new ArgumentOutOfRangeException(nameof(store), store, null),
    };
}
