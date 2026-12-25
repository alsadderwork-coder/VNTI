using System.Security.Cryptography;
using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Core.Services.Providers;
using Vnti.Core.Services.Security;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Security;
using Vnti.Infra.Services.Audit;

namespace Vnti.Infra.Services.Identity;

public sealed record StaffAccountView(Guid Id, string Email, string DisplayName, string Role, bool Active, bool InvitationPending, bool Locked, DateTimeOffset CreatedAt);

/// <summary>
/// Staff account administration for one deployment (FR-ADM-001 country users, FR-ADM-002 platform
/// staff). A country administrator manages officers of that node only; a platform administrator
/// manages platform staff only. Neither reaches traveller accounts or case content. New staff get an
/// invitation code by e-mail and choose their own password; nobody else ever sees it.
/// </summary>
public sealed class SvcStaffAccounts(UnitOfWork unitOfWork, SvcAudit audit, PasswordHasher hasher, INotificationProvider notifications, TimeProvider timeProvider, string? countryCode, SvcAccountAuth? auth = null)
{
    public static readonly TimeSpan InvitationLifetime = TimeSpan.FromHours(72);
    private const string CodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    private bool Platform => countryCode is null;

    private AccountKind Kind => Platform ? AccountKind.Platform : AccountKind.Officer;

    public async Task<IReadOnlyList<StaffAccountView>> ListAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var accounts = await unitOfWork.Session.Query<UserAccount>().Where(a => a.Kind == Kind).OrderBy(a => a.Email).ToListAsync(cancellationToken);
        return accounts.Select(a => ToView(a, now)).ToList();
    }

    public async Task<StaffAccountView> InviteAsync(string email, string displayName, string role, string actor, CancellationToken cancellationToken)
    {
        await RequireAssignableAsync(role, cancellationToken);
        var normalised = SvcAccountAuth.NormaliseEmail(email);
        if (normalised.Length is < 3 or > 254 || !normalised.Contains('@', StringComparison.Ordinal))
        {
            throw ServiceProblemException.Invalid("email", "a valid e-mail address is required");
        }

        if (string.IsNullOrWhiteSpace(displayName) || displayName.Length > 100)
        {
            throw ServiceProblemException.Invalid("displayName", "required, at most 100 characters");
        }

        var session = unitOfWork.Session;
        if (await session.Query<UserAccount>().AnyAsync(a => a.Email == normalised, cancellationToken))
        {
            throw ServiceProblemException.Conflict("email-taken", "an account with this email already exists");
        }

        var now = timeProvider.GetUtcNow();

        // The account starts with a random password nobody knows; it cannot sign in until the invitation is accepted.
        var account = UserAccount.Create(Guid.CreateVersion7(), Kind, normalised, hasher.Hash(Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))), role, displayName.Trim(), countryCode, now);
        await session.SaveAsync(account, cancellationToken);
        await audit.AppendAsync(session, new AuditEntry(actor, "staff.invited", AuditOutcomes.Succeeded, countryCode, TargetType: nameof(UserAccount), TargetId: account.Id.ToString(), Reason: $"role {role}"), cancellationToken);
        await SendInvitationAsync(account, now, cancellationToken);
        return ToView(account, now);
    }

    /// <summary>False for a wrong or expired code. Returns instead of throwing so the failed-attempt count is committed.</summary>
    public async Task<bool> AcceptInvitationAsync(string email, string code, string password, CancellationToken cancellationToken)
    {
        if (PasswordHasher.CheckPolicy(password, Kind) is { } policyProblem)
        {
            throw ServiceProblemException.Invalid("weak-password", policyProblem);
        }

        var normalised = SvcAccountAuth.NormaliseEmail(email);
        var session = unitOfWork.Session;
        var account = await session.Query<UserAccount>().SingleOrDefaultAsync(a => a.Email == normalised && a.Kind == Kind, cancellationToken);
        var now = timeProvider.GetUtcNow();
        if (account is null || account.EmailVerifiedAt is not null || account.EmailVerificationCodeHash is null || !account.Active)
        {
            return false;
        }

        var parts = account.EmailVerificationCodeHash.Split('|');
        var expires = DateTimeOffset.FromUnixTimeSeconds(long.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture));
        var presented = SvcAccountAuth.Hash($"{account.Id}:{(code ?? string.Empty).Trim().ToUpperInvariant()}");
        if (expires < now || !CryptographicOperations.FixedTimeEquals(Convert.FromHexString(parts[0]), Convert.FromHexString(presented)))
        {
            account.FailedSignIns++;
            if (account.FailedSignIns >= SvcAccountAuth.MaxFailedSignIns)
            {
                // Too many guesses: the invitation is void and an administrator must re-issue it.
                account.EmailVerificationCodeHash = null;
                account.FailedSignIns = 0;
            }

            await audit.AppendAsync(session, new AuditEntry(account.Id.ToString(), "staff.invitation-accepted", AuditOutcomes.Denied, countryCode, Reason: "wrong or expired code"), cancellationToken);
            return false;
        }

        account.PasswordHash = hasher.Hash(password);
        account.EmailVerifiedAt = now;
        account.EmailVerificationCodeHash = null;
        account.FailedSignIns = 0;
        await audit.AppendAsync(session, new AuditEntry(account.Id.ToString(), "staff.invitation-accepted", AuditOutcomes.Succeeded, countryCode, TargetType: nameof(UserAccount), TargetId: account.Id.ToString()), cancellationToken);
        return true;
    }

    /// <summary>
    /// ADR-063 (walkthrough item 1): "Forgot password" for a staff member. Sends a single-use code to the address when it
    /// belongs to an active staff account that accepted its invitation; does nothing otherwise. The caller answers the same.
    /// </summary>
    public async Task ForgotPasswordAsync(string email, CancellationToken cancellationToken)
    {
        if (auth is null || await auth.IssueResetCodeAsync(email, Kind, cancellationToken) is not { } issued)
        {
            return;
        }

        var where = Platform ? "the VNTI operations console" : $"the VNTI {countryCode} government portal";
        await notifications.SendAsync(issued.Account.Email, "Reset your VNTI password",
            $"Someone asked to reset the password of your account for {where}. Your code is {issued.Code}. It expires in {(int)SvcAccountAuth.ResetCodeLifetime.TotalMinutes} minutes and works once. If it was not you, ignore this message; your password stays as it is.",
            cancellationToken);
    }

    /// <summary>ADR-063: false for a wrong or expired code. On success every session of the account ends.</summary>
    public Task<bool> ResetPasswordAsync(string email, string code, string password, CancellationToken cancellationToken) =>
        auth is null ? Task.FromResult(false) : auth.ResetPasswordAsync(email, Kind, code, password, cancellationToken);

    public async Task<StaffAccountView> ReissueInvitationAsync(Guid id, string actor, CancellationToken cancellationToken)
    {
        var account = await LoadAsync(id, cancellationToken);
        if (account.EmailVerifiedAt is not null)
        {
            throw ServiceProblemException.Conflict("already-accepted", "the invitation was already accepted");
        }

        var now = timeProvider.GetUtcNow();
        account.FailedSignIns = 0;
        await audit.AppendAsync(unitOfWork.Session, new AuditEntry(actor, "staff.invitation-reissued", AuditOutcomes.Succeeded, countryCode, TargetType: nameof(UserAccount), TargetId: account.Id.ToString()), cancellationToken);
        await SendInvitationAsync(account, now, cancellationToken);
        return ToView(account, now);
    }

    // A new code replaces any earlier one. The pilot sends directly; a failed send leaves the
    // invitation in place and the administrator re-issues it.
    private async Task SendInvitationAsync(UserAccount account, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var code = RandomNumberGenerator.GetString(CodeAlphabet, 10);
        account.EmailVerificationCodeHash = $"{SvcAccountAuth.Hash($"{account.Id}:{code}")}|{(now + InvitationLifetime).ToUnixTimeSeconds()}";
        var where = Platform ? "the VNTI operations console" : $"the VNTI {countryCode} officer portal";
        await notifications.SendAsync(account.Email, "Your VNTI staff invitation", $"You have been invited to {where}. Your invitation code is {code}. It expires in {(int)InvitationLifetime.TotalHours} hours. Choose your password when you accept it.", cancellationToken);
    }

    public async Task<StaffAccountView> ChangeRoleAsync(Guid id, string role, string reason, string actor, CancellationToken cancellationToken)
    {
        await RequireAssignableAsync(role, cancellationToken);
        RequireReason(reason);
        var account = await LoadAsync(id, cancellationToken);
        RequireNotSelf(account, actor, "change your own role");
        if (account.Role == role)
        {
            return ToView(account, timeProvider.GetUtcNow());
        }

        await RequireAnotherAdminAsync(account, cancellationToken);
        var previous = account.Role;
        account.Role = role;
        await RevokeSessionsAsync(account.Id, cancellationToken);
        await audit.AppendAsync(unitOfWork.Session, new AuditEntry(actor, "staff.role-changed", AuditOutcomes.Succeeded, countryCode, TargetType: nameof(UserAccount), TargetId: account.Id.ToString(), Reason: $"{previous} to {role}: {reason.Trim()}"), cancellationToken);
        return ToView(account, timeProvider.GetUtcNow());
    }

    public async Task<StaffAccountView> SetActiveAsync(Guid id, bool active, string reason, string actor, CancellationToken cancellationToken)
    {
        RequireReason(reason);
        var account = await LoadAsync(id, cancellationToken);
        RequireNotSelf(account, actor, "deactivate or reactivate your own account");
        if (!active)
        {
            await RequireAnotherAdminAsync(account, cancellationToken);
            await RevokeSessionsAsync(account.Id, cancellationToken);
        }

        account.Active = active;
        await audit.AppendAsync(unitOfWork.Session, new AuditEntry(actor, active ? "staff.reactivated" : "staff.deactivated", AuditOutcomes.Succeeded, countryCode, TargetType: nameof(UserAccount), TargetId: account.Id.ToString(), Reason: reason.Trim()), cancellationToken);
        return ToView(account, timeProvider.GetUtcNow());
    }

    public async Task<StaffAccountView> UnlockAsync(Guid id, string actor, CancellationToken cancellationToken)
    {
        var account = await LoadAsync(id, cancellationToken);
        account.LockedUntil = null;
        account.FailedSignIns = 0;
        await audit.AppendAsync(unitOfWork.Session, new AuditEntry(actor, "staff.unlocked", AuditOutcomes.Succeeded, countryCode, TargetType: nameof(UserAccount), TargetId: account.Id.ToString()), cancellationToken);
        return ToView(account, timeProvider.GetUtcNow());
    }

    private async Task<UserAccount> LoadAsync(Guid id, CancellationToken cancellationToken)
    {
        var account = await unitOfWork.Session.GetAsync<UserAccount>(id, cancellationToken);
        return account is not null && account.Kind == Kind ? account : throw ServiceProblemException.NotFound("staff account");
    }

    private async Task RequireAssignableAsync(string role, CancellationToken cancellationToken)
    {
        // ADR-039: built-in staff roles and the deployment's active custom roles.
        var custom = AccessResolver.Editable(unitOfWork.Session)
            ? await unitOfWork.Session.Query<StaffRole>().Where(r => !r.BuiltIn && r.Active).Select(r => r.Code).ToListAsync(cancellationToken)
            : [];
        if (!Roles.StaffRolesFor(Platform).Contains(role) && !custom.Contains(role))
        {
            throw ServiceProblemException.Invalid("role", $"one of {string.Join(", ", Roles.StaffRolesFor(Platform).Concat(custom))}");
        }
    }

    private static void RequireReason(string reason)
    {
        if (string.IsNullOrWhiteSpace(reason) || reason.Length > 500)
        {
            throw ServiceProblemException.Invalid("reason", "record why, at most 500 characters");
        }
    }

    private static void RequireNotSelf(UserAccount account, string actor, string what)
    {
        if (account.Id.ToString() == actor)
        {
            throw ServiceProblemException.Forbidden("self-administration", $"you cannot {what}; ask another administrator");
        }
    }

    // A deployment must keep at least one active administrator, or nobody could manage it.
    private async Task RequireAnotherAdminAsync(UserAccount account, CancellationToken cancellationToken)
    {
        var admin = Roles.AdminRoleFor(Platform);
        if (account.Role != admin || !account.Active)
        {
            return;
        }

        var others = await unitOfWork.Session.Query<UserAccount>().CountAsync(a => a.Kind == Kind && a.Role == admin && a.Active && a.Id != account.Id, cancellationToken);
        if (others == 0)
        {
            throw ServiceProblemException.Conflict("last-administrator", "this is the last active administrator");
        }
    }

    private async Task RevokeSessionsAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var tokens = await unitOfWork.Session.Query<RefreshToken>().Where(t => t.AccountId == accountId && t.RevokedAt == null).ToListAsync(cancellationToken);
        foreach (var token in tokens)
        {
            token.RevokedAt = now;
        }
    }

    private static StaffAccountView ToView(UserAccount a, DateTimeOffset now) =>
        new(a.Id, a.Email, a.DisplayName, a.Role, a.Active, a.EmailVerifiedAt is null, a.LockedUntil > now, a.CreatedAt);
}
