using Vnti.Core.Domain.Enums;
namespace Vnti.Core.Domain.Entities;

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

    /// <summary>ADR-063 (walkthrough item 1): hash of the single-use password reset code, its expiry and the wrong attempts so far.</summary>
    public virtual string? PasswordResetHash { get; set; }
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
