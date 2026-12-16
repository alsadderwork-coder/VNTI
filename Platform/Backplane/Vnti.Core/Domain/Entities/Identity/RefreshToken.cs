namespace Vnti.Core.Domain.Entities;

/// <summary>One refresh token (stored as a hash). Rotated on every use; reuse of a rotated token revokes the family.</summary>
public class RefreshToken
{
    public virtual Guid Id { get; protected set; }
    public virtual Guid AccountId { get; protected set; }
    public virtual Guid FamilyId { get; protected set; }
    public virtual string TokenHash { get; protected set; } = string.Empty;
    public virtual DateTimeOffset IssuedAt { get; protected set; }
    public virtual DateTimeOffset ExpiresAt { get; protected set; }
    public virtual DateTimeOffset? UsedAt { get; set; }
    public virtual DateTimeOffset? RevokedAt { get; set; }

    protected RefreshToken()
    {
    }

    public static RefreshToken Create(Guid id, Guid accountId, Guid familyId, string tokenHash, DateTimeOffset issuedAt, DateTimeOffset expiresAt) => new()
    {
        Id = id,
        AccountId = accountId,
        FamilyId = familyId,
        TokenHash = tokenHash,
        IssuedAt = issuedAt,
        ExpiresAt = expiresAt,
    };
}
