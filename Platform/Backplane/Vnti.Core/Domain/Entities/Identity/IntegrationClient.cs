using Vnti.Core.Domain.Enums;
namespace Vnti.Core.Domain.Entities;

/// <summary>
/// Someone this country lets call it (ADR-039, ADR-047): another member country, or an outside system that calls the API
/// on its own. Client id, a secret stored only as a hash, a TOTP key stored encrypted, the permissions granted and the
/// networks it may call from. A request from any other address is refused and audited.
/// </summary>
public class IntegrationClient
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual string ClientId { get; protected set; } = string.Empty;

    /// <summary>The member country this grant is for, or null for an outside system. Never changes.</summary>
    public virtual string? MemberCountry { get; protected set; }
    public virtual string Name { get; set; } = string.Empty;
    public virtual string? Description { get; set; }
    public virtual string SecretHash { get; set; } = string.Empty;

    /// <summary>The TOTP key under the node's field key. Null on a client from before ADR-047: no token until a key is made.</summary>
    public virtual string? TotpKeyProtected { get; set; }

    /// <summary>The time step of the last accepted code; the same or an older one is refused.</summary>
    public virtual long? TotpLastStep { get; set; }
    public virtual DateTimeOffset? TotpRotatedAt { get; set; }

    /// <summary>JSON array of permission codes.</summary>
    public virtual string ScopesJson { get; set; } = "[]";

    /// <summary>ADR-055: JSON array of role codes; an outside system holds their permissions that an outside system may hold.</summary>
    public virtual string RolesJson { get; set; } = "[]";

    /// <summary>ADR-055: the period the client may be used in; outside it no token is issued and no call accepted.</summary>
    public virtual DateTimeOffset? AccessFrom { get; set; }

    public virtual DateTimeOffset? AccessUntil { get; set; }

    public virtual bool InWindow(DateTimeOffset at) => (AccessFrom is null || AccessFrom <= at) && (AccessUntil is null || AccessUntil > at);

    /// <summary>JSON array of IP addresses and CIDR ranges.</summary>
    public virtual string NetworksJson { get; set; } = "[]";

    /// <summary>Counts changes to the grant, so the traveller service's copy never goes back to an older one.</summary>
    public virtual int Revision { get; set; }

    public virtual IntegrationClientStatus Status { get; set; }
    public virtual string CreatedBy { get; protected set; } = string.Empty;
    public virtual DateTimeOffset CreatedAt { get; protected set; }

    /// <summary>Who last created, changed or reinstated the grant. Somebody else has to approve it.</summary>
    public virtual string ChangedBy { get; set; } = string.Empty;
    public virtual string? ApprovedBy { get; set; }
    public virtual DateTimeOffset? ApprovedAt { get; set; }
    public virtual DateTimeOffset? SecretRotatedAt { get; set; }
    public virtual DateTimeOffset? LastUsedAt { get; set; }
    public virtual string? LastUsedFrom { get; set; }

    protected IntegrationClient()
    {
    }

    public static IntegrationClient Create(Guid id, string clientId, string? memberCountry, string name, string? description, string secretHash, string totpKeyProtected, string scopesJson, string networksJson, string actor, DateTimeOffset now) => new()
    {
        Id = id,
        ClientId = clientId,
        MemberCountry = memberCountry,
        Name = name,
        Description = description,
        SecretHash = secretHash,
        SecretRotatedAt = now,
        TotpKeyProtected = totpKeyProtected,
        TotpRotatedAt = now,
        ScopesJson = scopesJson,
        NetworksJson = networksJson,
        Revision = 1,
        Status = IntegrationClientStatus.Pending,
        CreatedBy = actor,
        CreatedAt = now,
        ChangedBy = actor,
    };
}
