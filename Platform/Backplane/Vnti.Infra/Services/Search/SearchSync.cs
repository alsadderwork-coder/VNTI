using Vnti.Core.Domain.Enums;

namespace Vnti.Infra.Services.Search;

/// <summary>Payload of the local search sync message (ADR-045): which entity changed. The handler reads the entity
/// again from PostgreSQL, so the message never carries case or profile data.</summary>
public sealed record SearchSyncV1(string EntityType, Guid EntityId, bool Deleted);

public static class SearchSync
{
    public const string Purpose = "search-sync";

    /// <summary>One message type per store, so the dispatcher runs the handler in that store's transaction.</summary>
    public static string MessageType(StoreKind store) => $"search.sync.{store.ToString().ToLowerInvariant()}.v1";
}
