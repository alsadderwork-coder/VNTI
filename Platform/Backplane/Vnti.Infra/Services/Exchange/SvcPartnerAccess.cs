using NHibernate;
using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Services;
using Vnti.Core.Services.Messaging;
using Vnti.Infra.NHibernate;
using Vnti.Infra.Security;
using Vnti.Infra.Services.Audit;
using Vnti.Infra.Services.Identity;

namespace Vnti.Infra.Services.Exchange;

/// <summary>One member country and the credential it gave this one. Never carries the secret or the key.</summary>
public sealed record PartnerCredentialView(string Country, string? ClientId, string? SavedBy, DateTimeOffset? SavedAt, DateTimeOffset? LastTokenAt, string? LastProblem, DateTimeOffset? LastProblemAt);

public sealed record PartnerCredentialInput(string ClientId, string ClientSecret, string TotpKey);

/// <summary>The token another country gave, or why there is none. Both null: no credential is stored for that country.</summary>
public sealed record PartnerToken(string? Token, DateTimeOffset? ExpiresAt, string? Problem);

/// <summary>What a country's token endpoint answered.</summary>
public sealed record PartnerTokenAnswer(string? Token, int ExpiresInSeconds, string? Problem);

/// <summary>
/// The credentials other member countries gave this one (ADR-047) and the tokens they buy. Works only in the node. The
/// credential's row stays locked while a token is fetched, so each one-time code is used once even with several replicas.
/// </summary>
public sealed class SvcPartnerAccess(UnitOfWork unitOfWork, SvcAudit audit, FieldProtector protector, IMemberDirectory directory, TimeProvider timeProvider, string countryCode)
{
    /// <summary>A token is replaced this long before it expires, so a message never arrives with an expired one.</summary>
    public static readonly TimeSpan RenewBefore = TimeSpan.FromMinutes(1);
    private const int MaxRetrySeconds = 60;

    /// <summary>Every other member, with or without a credential; a stored one for a country that left the list is shown too.</summary>
    public async Task<IReadOnlyList<PartnerCredentialView>> ListAsync(CancellationToken cancellationToken)
    {
        var stored = (await unitOfWork.Session.Query<PartnerCredential>().ToListAsync(cancellationToken)).ToDictionary(c => c.Id, StringComparer.Ordinal);
        return SvcIntegrationClients.OtherMembers(directory, countryCode).Union(stored.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal)
            .Select(country => stored.TryGetValue(country, out var c) ? ToView(c) : new PartnerCredentialView(country, null, null, null, null, null, null)).ToList();
    }

    public async Task<PartnerCredentialView> SaveAsync(string country, PartnerCredentialInput input, string actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        country = country.ToUpperInvariant();
        if (!SvcIntegrationClients.OtherMembers(directory, countryCode).Contains(country, StringComparer.Ordinal))
        {
            throw ServiceProblemException.Invalid("country", $"'{country}' is not another country in the member list");
        }

        var (clientId, secret, key) = (input.ClientId?.Trim(), input.ClientSecret?.Trim(), input.TotpKey?.Trim());
        if (string.IsNullOrEmpty(clientId) || clientId.Length > 100)
        {
            throw ServiceProblemException.Invalid("clientId", "enter the client ID the other country gave you");
        }

        if (string.IsNullOrEmpty(secret) || secret.Length > 500)
        {
            throw ServiceProblemException.Invalid("clientSecret", "enter the client secret the other country gave you");
        }

        if (!Totp.IsKey(key))
        {
            throw ServiceProblemException.Invalid("totpKey", "the TOTP key must be Base32 text (letters A to Z and digits 2 to 7), at least 26 characters");
        }

        var credential = await unitOfWork.Session.GetAsync<PartnerCredential>(country, LockMode.Upgrade, cancellationToken);
        var known = credential is not null;
        credential ??= PartnerCredential.Create(country);
        credential.Replace(clientId, protector.Protect(secret), protector.Protect(key!), actor, timeProvider.GetUtcNow());
        if (!known)
        {
            await unitOfWork.Session.SaveAsync(credential, cancellationToken);
        }

        await AuditAsync(actor, known ? "partner-credential.replaced" : "partner-credential.saved", credential, null, cancellationToken);
        return ToView(credential);
    }

    public async Task RemoveAsync(string country, string actor, CancellationToken cancellationToken)
    {
        var credential = await unitOfWork.Session.GetAsync<PartnerCredential>(country.ToUpperInvariant(), LockMode.Upgrade, cancellationToken)
            ?? throw ServiceProblemException.NotFound("credential");
        await unitOfWork.Session.DeleteAsync(credential, cancellationToken);
        await AuditAsync(actor, "partner-credential.removed", credential, null, cancellationToken);
    }

    /// <summary>
    /// The token in force for a country, fetched with a new one-time code when there is none or it is about to expire.
    /// After a refusal it waits before it asks again, so a queue of messages never floods the other country.
    /// </summary>
    /// <param name="rejected">A token that country just refused; it is dropped when it is still the stored one.</param>
    /// <param name="fetch">Calls the country's token endpoint with client id, secret and code.</param>
    public async Task<PartnerToken> TokenAsync(string country, string? rejected, Func<string, string, string, CancellationToken, Task<PartnerTokenAnswer>> fetch, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(fetch);
        var credential = await unitOfWork.Session.GetAsync<PartnerCredential>(country.ToUpperInvariant(), LockMode.Upgrade, cancellationToken);
        if (credential is null)
        {
            return new PartnerToken(null, null, null);
        }

        var now = timeProvider.GetUtcNow();
        if (credential.TokenProtected is { } stored && credential.TokenExpiresAt > now + RenewBefore)
        {
            var token = protector.Unprotect(stored);
            if (token != rejected)
            {
                return new PartnerToken(token, credential.TokenExpiresAt, null);
            }
        }

        credential.TokenProtected = null;
        credential.TokenExpiresAt = null;
        if (credential.RetryAt > now)
        {
            return new PartnerToken(null, null, credential.LastProblem ?? "waiting before asking for a token again");
        }

        var step = Totp.StepAt(now);
        if (credential.TotpLastStep >= step)
        {
            return new PartnerToken(null, null, "waiting for the next one-time code");
        }

        PartnerTokenAnswer answer;
        try
        {
            answer = await fetch(credential.ClientId, protector.Unprotect(credential.SecretProtected), Totp.CodeAt(protector.Unprotect(credential.TotpKeyProtected), step), cancellationToken);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            answer = new PartnerTokenAnswer(null, 0, $"{country} cannot be reached: {exception.Message}");
        }

        if (answer.Token is null)
        {
            credential.Failures++;
            credential.LastProblem = answer.Problem is { Length: > 300 } text ? text[..300] : answer.Problem ?? "no token";
            credential.LastProblemAt = now;
            credential.RetryAt = now.AddSeconds(Math.Min(MaxRetrySeconds, Math.Pow(2, Math.Min(credential.Failures, 6))));
            return new PartnerToken(null, null, credential.LastProblem);
        }

        credential.TotpLastStep = step;
        credential.TokenProtected = protector.Protect(answer.Token);
        credential.TokenExpiresAt = now.AddSeconds(answer.ExpiresInSeconds);
        credential.LastTokenAt = now;
        credential.LastProblem = null;
        credential.LastProblemAt = null;
        credential.Failures = 0;
        credential.RetryAt = null;
        return new PartnerToken(answer.Token, credential.TokenExpiresAt, null);
    }

    private Task AuditAsync(string actor, string action, PartnerCredential credential, string? reason, CancellationToken cancellationToken) =>
        audit.AppendAsync(unitOfWork.Session, new AuditEntry(actor, action, AuditOutcomes.Succeeded, countryCode, TargetType: nameof(PartnerCredential), TargetId: $"{credential.Id} {credential.ClientId}", Reason: reason), cancellationToken);

    private static PartnerCredentialView ToView(PartnerCredential c) => new(c.Id, c.ClientId, c.SavedBy, c.SavedAt, c.LastTokenAt, c.LastProblem, c.LastProblemAt);
}
