namespace Vnti.Core.Domain.Identity;

/// <summary>Who an account belongs to. Travellers live in the home vault, officers in their country's node, platform staff in the home.</summary>
public enum AccountKind
{
    Traveller,
    Officer,
    Platform,
}

/// <summary>
/// A sign-in account of one deployment (ADR-020). Password hashes only; lockout state lives here.
/// MFA is deferred (FR-ID-002 deviation); <see cref="SecondFactor"/> is the extension point.
/// </summary>
public class UserAccount
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual AccountKind Kind { get; protected set; }
    public virtual string Email { get; protected set; } = string.Empty;
    public virtual string PasswordHash { get; set; } = string.Empty;
    public virtual string? CountryCode { get; protected set; }
    public virtual string Role { get; set; } = string.Empty;
    public virtual string DisplayName { get; set; } = string.Empty;
    public virtual DateTimeOffset? EmailVerifiedAt { get; set; }
    public virtual string? EmailVerificationCodeHash { get; set; }
    public virtual int FailedSignIns { get; set; }
    public virtual DateTimeOffset? LockedUntil { get; set; }
    public virtual string? SecondFactor { get; set; }
    public virtual bool Active { get; set; }
    public virtual DateTimeOffset CreatedAt { get; protected set; }

    protected UserAccount()
    {
    }

    public static UserAccount Create(Guid id, AccountKind kind, string email, string passwordHash, string role, string displayName, string? countryCode, DateTimeOffset now) => new()
    {
        Id = id,
        Kind = kind,
        Email = email.Trim().ToLowerInvariant(),
        PasswordHash = passwordHash,
        Role = role,
        DisplayName = displayName,
        CountryCode = countryCode,
        Active = true,
        CreatedAt = now,
    };
}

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
