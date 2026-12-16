using Vnti.Core.Domain.Enums;
namespace Vnti.Core.Domain.Entities;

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
