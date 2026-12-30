using System.Security.Cryptography;
using System.Text;
using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Core.Services.Security;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Security;
using Vnti.Infra.Security.Tokens;
using Vnti.Infra.Services.Audit;

namespace Vnti.Infra.Services.Identity;

/// <param name="Code">Names a failure the sign-in page acts on: one of the constants below.</param>
/// <param name="RetryAt">When a locked account may try again.</param>
public sealed record SignInResult(bool Succeeded, string? Failure, string? AccessToken, string? RefreshToken, int ExpiresInSeconds, AccountView? Account, string? Code = null, DateTimeOffset? RetryAt = null)
{
    /// <summary>Given only after the right password.</summary>
    public const string EmailNotVerified = "email-not-verified";

    // ADR-096: a traveller is told what is wrong, so they know whether to register, correct the password or wait. Staff
    // accounts keep the one general answer (BR-AUTH-03).
    public const string NotRegistered = "not-registered";
    public const string WrongPassword = "wrong-password";

    /// <summary>With <see cref="RetryAt"/>.</summary>
    public const string Locked = "locked";
}

public sealed record AccountView(Guid Id, string Email, string DisplayName, string Role, string? CountryCode, AccountKind Kind, IReadOnlyList<string>? Permissions = null);

/// <summary>
/// Sign-in for one store's accounts (ADR-020): PBKDF2 passwords, lockout after repeated failures,
/// RS256 access tokens and rotating refresh tokens (reuse of a rotated token revokes the family).
/// MFA is deferred (FR-ID-002 deviation); <see cref="UserAccount.SecondFactor"/> is the extension point.
/// </summary>
public sealed class SvcAccountAuth(UnitOfWork unitOfWork, SvcAudit audit, SvcAccessToken tokens, PasswordHasher hasher, TimeProvider timeProvider)
{
    public const int MaxFailedSignIns = 5;
    public static readonly TimeSpan LockoutPeriod = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan RefreshLifetime = TimeSpan.FromHours(12);

    /// <summary>ADR-096: "Remember me": how long a remembered sign-in lasts since its last use.</summary>
    public static readonly TimeSpan RememberedLifetime = TimeSpan.FromDays(30);
    private const string GenericFailure = "invalid email or password";

    public async Task<UserAccount> CreateAsync(AccountKind kind, string email, string password, string role, string displayName, string? countryCode, bool emailVerified, CancellationToken cancellationToken)
    {
        if (PasswordHasher.CheckPolicy(password, kind) is { } policyProblem)
        {
            throw ServiceProblemException.Invalid("weak-password", policyProblem);
        }

        if (!Roles.Exists(role) && !(AccessResolver.Editable(unitOfWork.Session) && await unitOfWork.Session.Query<StaffRole>().AnyAsync(r => r.Code == role && r.Active, cancellationToken)))
        {
            throw ServiceProblemException.Invalid("unknown-role", $"unknown role '{role}'");
        }

        var normalised = NormaliseEmail(email);
        var session = unitOfWork.Session;
        if (await session.Query<UserAccount>().AnyAsync(a => a.Email == normalised, cancellationToken))
        {
            throw ServiceProblemException.Conflict("email-taken", "an account with this email already exists");
        }

        var now = timeProvider.GetUtcNow();
        var account = UserAccount.Create(Guid.CreateVersion7(), kind, normalised, hasher.Hash(password), role, displayName, countryCode, now);
        if (emailVerified)
        {
            account.EmailVerifiedAt = now;
        }

        await session.SaveAsync(account, cancellationToken);
        await audit.AppendAsync(session, new AuditEntry("system", "account.created", AuditOutcomes.Succeeded, countryCode, TargetType: nameof(UserAccount), TargetId: account.Id.ToString()), cancellationToken);
        return account;
    }

    public async Task<SignInResult> SignInAsync(string email, string password, AccountKind expectedKind, CancellationToken cancellationToken, System.Net.IPAddress? from = null, bool remember = false)
    {
        var traveller = expectedKind == AccountKind.Traveller;
        var session = unitOfWork.Session;
        var now = timeProvider.GetUtcNow();
        var normalised = NormaliseEmail(email);
        var account = await session.Query<UserAccount>().SingleOrDefaultAsync(a => a.Email == normalised, cancellationToken);

        if (account is null || account.Kind != expectedKind || !account.Active)
        {
            // Spend comparable time so response timing does not reveal whether the account exists.
            PasswordHasher.Verify(password ?? string.Empty, hasher.Hash("timing-equaliser-value"));
            await AuditSignInAsync(null, normalised, "unknown account", cancellationToken);
            return traveller && account is null ? Failed("this e-mail address has no account here") with { Code = SignInResult.NotRegistered } : Failed(GenericFailure);
        }

        if (account.LockedUntil is { } lockedUntil && lockedUntil > now)
        {
            await AuditSignInAsync(account, normalised, "account locked", cancellationToken);
            var locked = Failed("account temporarily locked after repeated failures");
            return traveller ? locked with { Code = SignInResult.Locked, RetryAt = lockedUntil } : locked;
        }

        if (!PasswordHasher.Verify(password ?? string.Empty, account.PasswordHash))
        {
            account.FailedSignIns++;
            if (account.FailedSignIns >= MaxFailedSignIns)
            {
                account.LockedUntil = now + LockoutPeriod;
                account.FailedSignIns = 0;
            }

            await AuditSignInAsync(account, normalised, "wrong password", cancellationToken);
            return !traveller ? Failed(GenericFailure)
                : account.LockedUntil is { } until && until > now ? Failed("account temporarily locked after repeated failures") with { Code = SignInResult.Locked, RetryAt = until }
                : Failed("the password is not correct") with { Code = SignInResult.WrongPassword };
        }

        if (account.EmailVerifiedAt is null)
        {
            await AuditSignInAsync(account, normalised, "email not verified", cancellationToken);
            return Failed("email address not verified yet") with { Code = SignInResult.EmailNotVerified };
        }

        // ADR-055: attribute rules (access period, networks) are checked once the password is right, so they reveal nothing to a guesser.
        if (await AccessResolver.AttributeRefusalAsync(session, account.Id, from, now, checkNetwork: from is not null, cancellationToken) is { } refusal)
        {
            await AuditSignInAsync(account, normalised, refusal, cancellationToken);
            return Failed("your access does not allow signing in now or from this network");
        }

        account.FailedSignIns = 0;
        account.LockedUntil = null;
        await audit.AppendAsync(session, new AuditEntry(account.Id.ToString(), "auth.sign-in", AuditOutcomes.Succeeded, account.CountryCode, account.Role), cancellationToken);
        return await IssueAsync(account, Guid.CreateVersion7(), traveller && remember ? RememberedLifetime : RefreshLifetime, cancellationToken);
    }

    public async Task<SignInResult> RefreshAsync(string refreshToken, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var now = timeProvider.GetUtcNow();
        var hash = Hash(refreshToken);
        var stored = await session.Query<RefreshToken>().SingleOrDefaultAsync(t => t.TokenHash == hash, cancellationToken);
        if (stored is null || stored.RevokedAt is not null || stored.ExpiresAt <= now)
        {
            return Failed("refresh token not valid");
        }

        if (stored.UsedAt is not null)
        {
            // Reuse of a rotated token: assume theft and revoke the whole family.
            await RevokeFamilyAsync(stored.FamilyId, now, cancellationToken);
            await audit.AppendAsync(session, new AuditEntry(stored.AccountId.ToString(), "auth.refresh-reuse", AuditOutcomes.Denied, Reason: "rotated refresh token presented again; family revoked"), cancellationToken);
            return Failed("refresh token not valid");
        }

        var account = await session.GetAsync<UserAccount>(stored.AccountId, cancellationToken);
        if (account is null || !account.Active)
        {
            return Failed("refresh token not valid");
        }

        // ADR-055: a refresh after the access period ends gives no new token. The network is checked on each call.
        if (await AccessResolver.AttributeRefusalAsync(session, account.Id, null, now, checkNetwork: false, cancellationToken) is { } refusal)
        {
            await RevokeFamilyAsync(stored.FamilyId, now, cancellationToken);
            await audit.AppendAsync(session, new AuditEntry(account.Id.ToString(), "auth.refresh", AuditOutcomes.Denied, account.CountryCode, account.Role, Reason: refusal), cancellationToken);
            return Failed("refresh token not valid");
        }

        stored.UsedAt = now;
        // A remembered sign-in stays one for as long as it is used.
        return await IssueAsync(account, stored.FamilyId, stored.ExpiresAt - stored.IssuedAt > RefreshLifetime ? RememberedLifetime : RefreshLifetime, cancellationToken);
    }

    public async Task SignOutAsync(string refreshToken, CancellationToken cancellationToken)
    {
        var hash = Hash(refreshToken);
        var stored = await unitOfWork.Session.Query<RefreshToken>().SingleOrDefaultAsync(t => t.TokenHash == hash, cancellationToken);
        if (stored is not null)
        {
            await RevokeFamilyAsync(stored.FamilyId, timeProvider.GetUtcNow(), cancellationToken);
        }
    }

    public async Task<AccountView?> GetAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var account = await unitOfWork.Session.GetAsync<UserAccount>(accountId, cancellationToken);
        return account is null ? null : ToView(account);
    }

    public static string NormaliseEmail(string? email) => (email ?? string.Empty).Trim().ToLowerInvariant();

    public static string Hash(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    /// <summary>ADR-063 (walkthrough item 1): how long a password reset code can be used.</summary>
    public static readonly TimeSpan ResetCodeLifetime = TimeSpan.FromMinutes(30);
    private const string ResetAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    /// <summary>
    /// ADR-063: a single-use reset code for the account with this address, or null when there is none (or it is a staff
    /// account still to accept its invitation, or switched off). The caller sends the code and answers the same either
    /// way, so the response never tells whether the address has an account. A new code replaces any earlier one.
    /// </summary>
    public async Task<(UserAccount Account, string Code)?> IssueResetCodeAsync(string email, AccountKind kind, CancellationToken cancellationToken)
    {
        var normalised = NormaliseEmail(email);
        var account = await unitOfWork.Session.Query<UserAccount>().SingleOrDefaultAsync(a => a.Email == normalised && a.Kind == kind, cancellationToken);
        if (account is null || !account.Active || (kind != AccountKind.Traveller && account.EmailVerifiedAt is null))
        {
            await audit.AppendAsync(unitOfWork.Session, new AuditEntry("anonymous", "auth.password-reset-requested", AuditOutcomes.Denied, TargetType: "email-hash", TargetId: Hash(normalised)[..16], Reason: "no active account"), cancellationToken);
            return null;
        }

        var code = RandomNumberGenerator.GetString(ResetAlphabet, 8);
        account.PasswordResetHash = $"{Hash($"{account.Id}:reset:{code}")}|{(timeProvider.GetUtcNow() + ResetCodeLifetime).ToUnixTimeSeconds()}|0";
        await audit.AppendAsync(unitOfWork.Session, new AuditEntry(account.Id.ToString(), "auth.password-reset-requested", AuditOutcomes.Succeeded, account.CountryCode, account.Role, TargetType: nameof(UserAccount), TargetId: account.Id.ToString()), cancellationToken);
        return (account, code);
    }

    /// <summary>
    /// ADR-063: sets a new password with a reset code. The code works once; five wrong codes void it. On success every
    /// session of the account ends (all refresh tokens are revoked; an access token already issued lapses at its expiry),
    /// a lockout is lifted, and a traveller's address counts as confirmed, since the code reached it. False for a wrong or
    /// expired code; returns instead of throwing so the attempt count is committed.
    /// </summary>
    public async Task<bool> ResetPasswordAsync(string email, AccountKind kind, string code, string newPassword, CancellationToken cancellationToken)
    {
        if (PasswordHasher.CheckPolicy(newPassword, kind) is { } policyProblem)
        {
            throw ServiceProblemException.Invalid("weak-password", policyProblem);
        }

        var normalised = NormaliseEmail(email);
        var session = unitOfWork.Session;
        var account = await session.Query<UserAccount>().SingleOrDefaultAsync(a => a.Email == normalised && a.Kind == kind, cancellationToken);
        if (account?.PasswordResetHash is not { } stored || !account.Active)
        {
            return false;
        }

        var parts = stored.Split('|');
        var now = timeProvider.GetUtcNow();
        var expires = DateTimeOffset.FromUnixTimeSeconds(long.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture));
        var presented = Hash($"{account.Id}:reset:{(code ?? string.Empty).Trim().ToUpperInvariant()}");
        if (expires < now || !CryptographicOperations.FixedTimeEquals(Convert.FromHexString(parts[0]), Convert.FromHexString(presented)))
        {
            var attempts = int.Parse(parts[2], System.Globalization.CultureInfo.InvariantCulture) + 1;
            account.PasswordResetHash = expires < now || attempts >= MaxFailedSignIns ? null : $"{parts[0]}|{parts[1]}|{attempts}";
            await audit.AppendAsync(session, new AuditEntry(account.Id.ToString(), "auth.password-reset", AuditOutcomes.Denied, account.CountryCode, account.Role, TargetType: nameof(UserAccount), TargetId: account.Id.ToString(), Reason: "wrong or expired code"), cancellationToken);
            return false;
        }

        account.PasswordHash = hasher.Hash(newPassword);
        account.PasswordResetHash = null;
        account.FailedSignIns = 0;
        account.LockedUntil = null;
        if (kind == AccountKind.Traveller && account.EmailVerifiedAt is null)
        {
            account.EmailVerifiedAt = now;
            account.EmailVerificationCodeHash = null;
        }

        foreach (var token in await session.Query<RefreshToken>().Where(t => t.AccountId == account.Id && t.RevokedAt == null).ToListAsync(cancellationToken))
        {
            token.RevokedAt = now;
        }

        await audit.AppendAsync(session, new AuditEntry(account.Id.ToString(), "auth.password-reset", AuditOutcomes.Succeeded, account.CountryCode, account.Role, TargetType: nameof(UserAccount), TargetId: account.Id.ToString(), Reason: "all sessions ended"), cancellationToken);
        return true;
    }

    public static AccountView ToView(UserAccount account) => new(account.Id, account.Email, account.DisplayName, account.Role, account.CountryCode, account.Kind);

    private async Task<SignInResult> IssueAsync(UserAccount account, Guid familyId, TimeSpan lifetime, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var refresh = Base64UrlToken(32);
        await unitOfWork.Session.SaveAsync(RefreshToken.Create(Guid.CreateVersion7(), account.Id, familyId, Hash(refresh), now, now + lifetime), cancellationToken);
        // ADR-039: the role's current permissions plus the person's active exceptions.
        var permissions = await AccessResolver.EffectiveAsync(unitOfWork.Session, account, now, cancellationToken);
        var access = tokens.Issue(account.Id.ToString(), account.CountryCode, account.Role, permissions);
        return new SignInResult(true, null, access, refresh, (int)tokens.Lifetime.TotalSeconds, ToView(account) with { Permissions = permissions });
    }

    private async Task RevokeFamilyAsync(Guid familyId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var family = await unitOfWork.Session.Query<RefreshToken>().Where(t => t.FamilyId == familyId && t.RevokedAt == null).ToListAsync(cancellationToken);
        foreach (var token in family)
        {
            token.RevokedAt = now;
        }
    }

    private Task AuditSignInAsync(UserAccount? account, string email, string reason, CancellationToken cancellationToken) =>
        audit.AppendAsync(
            unitOfWork.Session,
            new AuditEntry(account?.Id.ToString() ?? "anonymous", "auth.sign-in", AuditOutcomes.Denied, account?.CountryCode, account?.Role, TargetType: "email-hash", TargetId: Hash(email)[..16], Reason: reason),
            cancellationToken);

    private static SignInResult Failed(string reason) => new(false, reason, null, null, 0, null);

    public static string Base64UrlToken(int bytes) =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(bytes)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
