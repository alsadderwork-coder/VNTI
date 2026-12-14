using System.Security.Cryptography;
using NHibernate.Linq;
using Vnti.Core.Domain.Audit;
using Vnti.Core.Domain.Identity;
using Vnti.Core.Domain.Messaging;
using Vnti.Core.Domain.Travellers;
using Vnti.Core.Services;
using Vnti.Core.Services.Messaging;
using Vnti.Core.Services.Security;
using Vnti.Infra.Audit;
using Vnti.Infra.Messaging;
using Vnti.Infra.Persistence;
using Vnti.Infra.Services.Identity;

namespace Vnti.Infra.Services.Hub;

/// <summary>
/// Traveller self-registration in the Hub vault (SRS 7.1): account, empty profile with a random
/// VNTI Traveller ID, and e-mail verification by a one-time code sent through the notification port.
/// </summary>
public sealed class SvcTravellerAccounts(UnitOfWork vault, SvcAudit vaultAudit, SvcAccountAuth auth, TimeProvider timeProvider)
{
    public static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(30);

    public async Task<Guid> RegisterAsync(string email, string password, string displayName, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(email) || !email.Contains('@', StringComparison.Ordinal) || email.Length > 254)
        {
            throw ServiceProblemException.Invalid("email", "a valid email address is required");
        }

        var account = await auth.CreateAsync(AccountKind.Traveller, email, password, Roles.Traveller, string.IsNullOrWhiteSpace(displayName) ? email : displayName.Trim(), null, emailVerified: false, cancellationToken);
        var traveller = Traveller.Create(Guid.CreateVersion7(), account.Id, timeProvider.GetUtcNow());
        await vault.Session.SaveAsync(traveller, cancellationToken);
        await IssueCodeAsync(account, cancellationToken);
        return account.Id;
    }

    public async Task ResendCodeAsync(string email, CancellationToken cancellationToken)
    {
        var account = await FindAsync(email, cancellationToken);
        if (account is { EmailVerifiedAt: null })
        {
            await IssueCodeAsync(account, cancellationToken);
        }
    }

    public async Task<bool> VerifyEmailAsync(string email, string code, CancellationToken cancellationToken)
    {
        var account = await FindAsync(email, cancellationToken);
        if (account is null || account.EmailVerifiedAt is not null || account.EmailVerificationCodeHash is null)
        {
            return false;
        }

        var parts = account.EmailVerificationCodeHash.Split('|');
        var expires = DateTimeOffset.FromUnixTimeSeconds(long.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture));
        if (expires < timeProvider.GetUtcNow() || !CryptographicOperations.FixedTimeEquals(Convert.FromHexString(parts[0]), Convert.FromHexString(SvcAccountAuth.Hash($"{account.Id}:{code?.Trim()}"))))
        {
            account.FailedSignIns++;
            if (account.FailedSignIns >= SvcAccountAuth.MaxFailedSignIns)
            {
                account.EmailVerificationCodeHash = null;
                account.FailedSignIns = 0;
            }

            await vaultAudit.AppendAsync(vault.Session, new AuditEntry(account.Id.ToString(), "account.email-verification", AuditOutcomes.Denied, Reason: "wrong or expired code"), cancellationToken);
            return false;
        }

        account.EmailVerifiedAt = timeProvider.GetUtcNow();
        account.EmailVerificationCodeHash = null;
        account.FailedSignIns = 0;
        await vaultAudit.AppendAsync(vault.Session, new AuditEntry(account.Id.ToString(), "account.email-verification", AuditOutcomes.Succeeded), cancellationToken);
        return true;
    }

    private async Task IssueCodeAsync(UserAccount account, CancellationToken cancellationToken)
    {
        var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
        var expires = timeProvider.GetUtcNow() + CodeLifetime;
        account.EmailVerificationCodeHash = $"{SvcAccountAuth.Hash($"{account.Id}:{code}")}|{expires.ToUnixTimeSeconds()}";
        await vault.Session.EnqueueAsync(
            OutboxMessage.LocalRecipient,
            MessageTypes.NotifyTraveller,
            MessagePurposes.TravellerNotification,
            account.Id.ToString(),
            new NotifyTravellerV1(account.Id, "Your VNTI verification code", $"Your verification code is {code}. It expires in {(int)CodeLifetime.TotalMinutes} minutes."),
            timeProvider.GetUtcNow(),
            cancellationToken);
    }

    private async Task<UserAccount?> FindAsync(string email, CancellationToken cancellationToken)
    {
        var normalised = SvcAccountAuth.NormaliseEmail(email);
        return await vault.Session.Query<UserAccount>().SingleOrDefaultAsync(a => a.Email == normalised && a.Kind == AccountKind.Traveller, cancellationToken);
    }
}
