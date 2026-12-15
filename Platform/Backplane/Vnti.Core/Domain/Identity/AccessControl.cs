namespace Vnti.Core.Domain.Identity;

/// <summary>
/// A staff role of this deployment (ADR-039, after AMAN's role editor): a name and the permissions it grants.
/// Seeded with the built-in roles; administrators edit the permissions and add roles of their own. The permission
/// codes come from the code catalogue, so a role can never grant something the software does not know.
/// </summary>
public class StaffRole
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual string Code { get; protected set; } = string.Empty;
    public virtual string Name { get; set; } = string.Empty;
    public virtual string? NameAr { get; set; }
    public virtual string? Description { get; set; }

    /// <summary>JSON array of permission codes.</summary>
    public virtual string PermissionsJson { get; set; } = "[]";

    /// <summary>Built-in roles cannot be deleted or renamed; their permissions can change, within the guard rails.</summary>
    public virtual bool BuiltIn { get; protected set; }

    public virtual bool Active { get; set; }
    public virtual string UpdatedBy { get; set; } = string.Empty;
    public virtual DateTimeOffset UpdatedAt { get; set; }

    protected StaffRole()
    {
    }

    public static StaffRole Create(Guid id, string code, string name, string? nameAr, string? description, string permissionsJson, bool builtIn, string actor, DateTimeOffset now) => new()
    {
        Id = id,
        Code = code,
        Name = name,
        NameAr = nameAr,
        Description = description,
        PermissionsJson = permissionsJson,
        BuiltIn = builtIn,
        Active = true,
        UpdatedBy = actor,
        UpdatedAt = now,
    };
}

/// <summary>
/// A per-person exception to their role (ADR-039, after AMAN's user permission overrides): grant or deny one
/// permission, from a start to an optional end, with a reason. Revoked rather than deleted, so the history stays.
/// </summary>
public class PermissionOverride
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual Guid AccountId { get; protected set; }
    public virtual string Permission { get; protected set; } = string.Empty;
    public virtual bool IsGrant { get; protected set; }
    public virtual DateTimeOffset StartsAt { get; protected set; }
    public virtual DateTimeOffset? EndsAt { get; protected set; }
    public virtual string Reason { get; protected set; } = string.Empty;
    public virtual string CreatedBy { get; protected set; } = string.Empty;
    public virtual DateTimeOffset CreatedAt { get; protected set; }
    public virtual string? RevokedBy { get; set; }
    public virtual DateTimeOffset? RevokedAt { get; set; }

    protected PermissionOverride()
    {
    }

    public virtual bool ActiveAt(DateTimeOffset at) => RevokedAt is null && StartsAt <= at && (EndsAt is null || EndsAt > at);

    public static PermissionOverride Create(Guid id, Guid accountId, string permission, bool grant, DateTimeOffset startsAt, DateTimeOffset? endsAt, string reason, string actor, DateTimeOffset now) => new()
    {
        Id = id,
        AccountId = accountId,
        Permission = permission,
        IsGrant = grant,
        StartsAt = startsAt,
        EndsAt = endsAt,
        Reason = reason,
        CreatedBy = actor,
        CreatedAt = now,
    };
}

public enum IntegrationClientStatus
{
    /// <summary>Created by one administrator; cannot obtain a token until a second one approves it.</summary>
    Pending,
    Active,
    Suspended,
}

/// <summary>
/// A system that calls this deployment's API on its own (ADR-039, after AMAN's integration clients): client id, a
/// secret stored only as a hash and shown once, the permissions it may use and the networks it may call from.
/// A token request or a call from any other address is refused and audited.
/// </summary>
public class IntegrationClient
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual string ClientId { get; protected set; } = string.Empty;
    public virtual string Name { get; set; } = string.Empty;
    public virtual string? Description { get; set; }
    public virtual string SecretHash { get; set; } = string.Empty;

    /// <summary>JSON array of permission codes.</summary>
    public virtual string ScopesJson { get; set; } = "[]";

    /// <summary>JSON array of IP addresses and CIDR ranges.</summary>
    public virtual string NetworksJson { get; set; } = "[]";

    public virtual IntegrationClientStatus Status { get; set; }
    public virtual string CreatedBy { get; protected set; } = string.Empty;
    public virtual DateTimeOffset CreatedAt { get; protected set; }
    public virtual string? ApprovedBy { get; set; }
    public virtual DateTimeOffset? ApprovedAt { get; set; }
    public virtual DateTimeOffset? SecretRotatedAt { get; set; }
    public virtual DateTimeOffset? LastUsedAt { get; set; }
    public virtual string? LastUsedFrom { get; set; }

    protected IntegrationClient()
    {
    }

    public static IntegrationClient Create(Guid id, string clientId, string name, string? description, string secretHash, string scopesJson, string networksJson, string actor, DateTimeOffset now) => new()
    {
        Id = id,
        ClientId = clientId,
        Name = name,
        Description = description,
        SecretHash = secretHash,
        ScopesJson = scopesJson,
        NetworksJson = networksJson,
        Status = IntegrationClientStatus.Pending,
        CreatedBy = actor,
        CreatedAt = now,
    };
}
