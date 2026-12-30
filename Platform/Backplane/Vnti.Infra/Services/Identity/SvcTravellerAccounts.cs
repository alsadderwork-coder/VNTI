using System.Security.Cryptography;
using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Core.Services.Messaging;
using Vnti.Core.Services.Security;
using Vnti.Infra.Integration;
using Vnti.Infra.Messaging;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Attachments;
using Vnti.Infra.Services.Audit;
using Vnti.Infra.Services.Catalogue;
using Vnti.Infra.Services.Exchange;
using Vnti.Infra.Services.Financial;
using Vnti.Infra.Services.Notifications;
using Vnti.Infra.Services.Trips;
using Vnti.Infra.Services.Trust;
using Vnti.Infra.Services.Wallet;
using Vnti.Infra.Settings;

namespace Vnti.Infra.Services.Identity;

/// <summary>
/// Traveller self-registration in the home service vault (SRS 7.1): account, empty profile with a random
/// VNTI Traveller ID, and e-mail verification by a one-time code sent through the notification port.
/// </summary>
public sealed class SvcTravellerAccounts(UnitOfWork vault, SvcAudit vaultAudit, SvcAccountAuth auth, HomeSettings home, SvcCatalogue catalogue, TimeProvider timeProvider)
{
    private const int MaxName = 200;
    public static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(30);

    public async Task<Guid> RegisterAsync(string email, string password, string displayName, string? language, CancellationToken cancellationToken, string? nationality = null)
    {
        if (string.IsNullOrWhiteSpace(email) || !email.Contains('@', StringComparison.Ordinal) || email.Length > 254)
        {
            throw ServiceProblemException.Invalid("email", "a valid email address is required");
        }

        // ADR-096: the name is asked once, here, and fills the profile's name field; one word is a complete name (Doc 9303 Part 3).
        var name = string.Join(' ', (displayName ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (name.Length is 0 or > MaxName || !name.Any(char.IsLetter) || name.Any(c => char.IsControl(c) || char.IsDigit(c)))
        {
            throw ServiceProblemException.Invalid("displayName", $"your name as written in the passport is required, at most {MaxName} characters");
        }

        var registered = nationality is null ? null : await CheckNationalityAsync(nationality, cancellationToken);
        var account = await auth.CreateAsync(AccountKind.Traveller, email, password, Roles.Traveller, name, null, emailVerified: false, cancellationToken);
        var traveller = Traveller.Create(Guid.CreateVersion7(), account.Id, TravellerNotices.Normalise(language), timeProvider.GetUtcNow());
        traveller.RegisteredNationality = registered;
        traveller.Nationality = registered;
        await vault.Session.SaveAsync(traveller, cancellationToken);
        await IssueCodeAsync(account, traveller.PreferredLanguage, cancellationToken);
        return account.Id;
    }

    /// <summary>
    /// ADR-063 (walkthrough item 2), ADR-051 decision 1: checked before the account exists. This country's own citizens
    /// register here; a citizen of another member registers with that member; a citizen of a country that is not a
    /// member registers here only when this country hosts such profiles (ADR-061 then decides how it vets them).
    /// </summary>
    public async Task<string> CheckNationalityAsync(string nationality, CancellationToken cancellationToken)
    {
        var code = nationality.Trim().ToUpperInvariant();
        if (code.Length != 3 || !code.All(char.IsAsciiLetterUpper))
        {
            throw ServiceProblemException.Invalid("nationality", "choose your nationality (a 3-letter ICAO Doc 9303 code)");
        }

        if (code == home.NationalityCode)
        {
            return code;
        }

        var profiles = await catalogue.CountryProfilesAsync(cancellationToken);
        if (profiles.FirstOrDefault(p => p.NationalityCode == code) is { } member)
        {
            throw ServiceProblemException.Invalid("nationality-member", member.TravellerPortalUrl is { } portal
                ? $"citizens of {member.Country} create their account with {member.Country}'s traveller service: {portal}"
                : $"citizens of {member.Country} create their account with {member.Country}'s traveller service");
        }

        if (profiles.FirstOrDefault(p => p.Country == home.Country) is { AcceptsNonMemberNationals: false })
        {
            throw ServiceProblemException.Invalid("nationality-not-hosted", $"{home.Country} does not hold profiles of citizens of countries that are not members");
        }

        return code;
    }

    public async Task ResendCodeAsync(string email, CancellationToken cancellationToken)
    {
        var account = await FindAsync(email, cancellationToken);
        if (account is { EmailVerifiedAt: null })
        {
            var traveller = await vault.Session.Query<Traveller>().SingleOrDefaultAsync(t => t.AccountId == account.Id, cancellationToken);
            await IssueCodeAsync(account, traveller?.PreferredLanguage ?? "en", cancellationToken);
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

    private async Task IssueCodeAsync(UserAccount account, string language, CancellationToken cancellationToken)
    {
        var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
        var expires = timeProvider.GetUtcNow() + CodeLifetime;
        account.EmailVerificationCodeHash = $"{SvcAccountAuth.Hash($"{account.Id}:{code}")}|{expires.ToUnixTimeSeconds()}";
        var (subject, body) = TravellerNotices.VerificationCode(language, code, (int)CodeLifetime.TotalMinutes);
        await vault.Session.EnqueueAsync(
            OutboxMessage.LocalRecipient,
            MessageTypes.NotifyTraveller,
            MessagePurposes.TravellerNotification,
            account.Id.ToString(),
            new NotifyTravellerV1(account.Id, subject, body),
            timeProvider.GetUtcNow(),
            cancellationToken);
    }

    /// <summary>
    /// ADR-063 (walkthrough item 1): "Forgot password". Sends a single-use code to the address when it has a traveller
    /// account here; does nothing otherwise, and the caller answers the same either way.
    /// </summary>
    public async Task ForgotPasswordAsync(string email, CancellationToken cancellationToken)
    {
        if (await auth.IssueResetCodeAsync(email, AccountKind.Traveller, cancellationToken) is not { } issued)
        {
            return;
        }

        var traveller = await vault.Session.Query<Traveller>().SingleOrDefaultAsync(t => t.AccountId == issued.Account.Id, cancellationToken);
        var (subject, body) = TravellerNotices.PasswordResetCode(traveller?.PreferredLanguage ?? "en", issued.Code, (int)SvcAccountAuth.ResetCodeLifetime.TotalMinutes);
        await vault.Session.EnqueueAsync(OutboxMessage.LocalRecipient, MessageTypes.NotifyTraveller, MessagePurposes.TravellerNotification, $"{issued.Account.Id}:reset",
            new NotifyTravellerV1(issued.Account.Id, subject, body), timeProvider.GetUtcNow(), cancellationToken);
    }

    /// <summary>ADR-063: false for a wrong or expired code. On success every session of the account ends.</summary>
    public Task<bool> ResetPasswordAsync(string email, string code, string password, CancellationToken cancellationToken) =>
        auth.ResetPasswordAsync(email, AccountKind.Traveller, code, password, cancellationToken);

    /// <summary>The language for this traveller's notifications; the portal sets it when the traveller switches language.</summary>
    public async Task SetLanguageAsync(Guid accountId, string language, CancellationToken cancellationToken)
    {
        if (!Core.Services.Notifications.NotificationTemplateRules.Languages.Contains(language))
        {
            throw ServiceProblemException.Invalid("language", $"use one of {string.Join(", ", Core.Services.Notifications.NotificationTemplateRules.Languages)}");
        }

        var traveller = await vault.Session.Query<Traveller>().SingleOrDefaultAsync(t => t.AccountId == accountId, cancellationToken)
            ?? throw ServiceProblemException.NotFound("profile");
        traveller.PreferredLanguage = language;
        traveller.UpdatedAt = timeProvider.GetUtcNow();
    }

    private async Task<UserAccount?> FindAsync(string email, CancellationToken cancellationToken)
    {
        var normalised = SvcAccountAuth.NormaliseEmail(email);
        return await vault.Session.Query<UserAccount>().SingleOrDefaultAsync(a => a.Email == normalised && a.Kind == AccountKind.Traveller, cancellationToken);
    }
}
