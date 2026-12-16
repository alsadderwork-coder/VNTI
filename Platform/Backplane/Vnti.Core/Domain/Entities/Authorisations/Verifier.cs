namespace Vnti.Core.Domain.Entities;

/// <summary>
/// A registered relying party (carrier, border authority) allowed to check authorisations (FR-VER).
/// Authenticates with a signed client assertion; sees only its claim set.
/// </summary>
public class Verifier
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual string ClientId { get; protected set; } = string.Empty;
    public virtual string Name { get; set; } = string.Empty;
    public virtual string ClaimSet { get; set; } = string.Empty;
    public virtual string PublicJwk { get; set; } = string.Empty;
    public virtual bool Active { get; set; }
    public virtual DateTimeOffset CreatedAt { get; protected set; }

    protected Verifier()
    {
    }

    public static Verifier Create(Guid id, string clientId, string name, string claimSet, string publicJwk, DateTimeOffset now) => new()
    {
        Id = id,
        ClientId = clientId,
        Name = name,
        ClaimSet = claimSet,
        PublicJwk = publicJwk,
        Active = true,
        CreatedAt = now,
    };
}
