using System.Text.Json;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Core.Services.Messaging;
using Vnti.Core.Services.Security;
using Vnti.Infra.Messaging;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Security.Tokens;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Audit;
using Vnti.Infra.Services.Exchange;
using Vnti.Infra.Services.Integrations;
using Vnti.Infra.Services.Movement;
using Vnti.Infra.Services.Notifications;
using Vnti.Infra.Services.Payments;
using Vnti.Infra.Services.Reporting;
using Vnti.Infra.Services.Scheduling;
using Vnti.Infra.Services.Trips;
using Vnti.Infra.Services.Wallet;
using Vnti.Infra.Settings;

namespace Vnti.Infra.Services.Authorisations;

public static class ClaimSets
{
    /// <summary>Carriers learn only whether the traveller is authorised and until when.</summary>
    public const string Carrier = "carrier";

    /// <summary>Border authorities also see the authorisation number, product and holder name.</summary>
    public const string Border = "border";

    public static bool Exists(string claimSet) => claimSet is Carrier or Border;
}

public sealed record VerifierView(Guid Id, string ClientId, string Name, string ClaimSet, bool Active, DateTimeOffset CreatedAt);

public sealed record VerificationRequest(string DocumentNumber, string IssuingCountry);

/// <summary>
/// Which verification disclosures this destination's law requires to be withheld from the traveller's
/// disclosure log, by claim set, with the legal basis (configuration "Disclosure:Withhold"). Empty by default.
/// </summary>
public sealed class DisclosurePolicy(IReadOnlyDictionary<string, string> withheld)
{
    public string? WithheldBasis(string claimSet) => withheld.TryGetValue(claimSet, out var basis) && !string.IsNullOrWhiteSpace(basis) ? basis : null;
}

/// <summary>
/// The answer to a verifier. Result: authorised, not-authorised, requires-relink, pending-national (a linked
/// grant the national ETA or eVisa system has not yet registered) or lane-enrolment (lanes only, no visa
/// effect). VisaEffect and NationalReference are set for the border claim set (ADR-033 R2, R4); PartiallyVerified tells the officer no member's border has confirmed the person yet (ADR-061, ADR-034): confirm the person against the passport and capture fingerprints where the law requires; the entry recorded confirms them in person.
/// </summary>
/// <param name="EntriesAllowed">ADR-040: null for multiple entries.</param>
public sealed record VerificationResult(string Result, DateTimeOffset? ValidUntil, string? AuthorisationNumber, string? ProductCode, string? HolderName, DateTimeOffset CheckedAt, bool? FastTrack = null, bool? VisaEffect = null, string? NationalReference = null, bool? PartiallyVerified = null, int? EntriesAllowed = null, int? EntriesUsed = null);

/// <summary>
/// Remembers client assertion ids until they expire, so an assertion is used once (RFC 7523 section 3).
/// Stored in the node database, so the rule holds across replicas and restarts: a concurrent second insert
/// of the same id waits for the first transaction and then inserts nothing.
/// </summary>
public sealed class AssertionReplayGuard(UnitOfWork unitOfWork, TimeProvider timeProvider)
{
    public async Task<bool> TryUseAsync(string key, DateTimeOffset expiresAt, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        await session.CreateSQLQuery("DELETE FROM used_assertion WHERE expires_at < :now").SetParameter("now", timeProvider.GetUtcNow()).ExecuteUpdateAsync(cancellationToken);
        var inserted = await session.CreateSQLQuery("INSERT INTO used_assertion (assertion_key, expires_at) VALUES (:key, :expires) ON CONFLICT (assertion_key) DO NOTHING")
            .SetParameter("key", key)
            .SetParameter("expires", expiresAt)
            .ExecuteUpdateAsync(cancellationToken);
        return inserted == 1;
    }
}

/// <summary>
/// Relying-party verification (FR-VER): registered verifiers authenticate with a private-key JWT
/// client assertion (RFC 7523), receive a short access token carrying their claim set, and query by
/// document. Answers follow the claim set (minimum disclosure). Every check is audited.
/// </summary>
public sealed class SvcVerification(
    UnitOfWork unitOfWork,
    SvcAudit audit,
    SvcAccessToken tokens,
    SvcCaseStatus caseStatus,
    AssertionReplayGuard replayGuard,
    NodeSettings node,
    DisclosurePolicy disclosurePolicy,
    TimeProvider timeProvider)
{
    public const string ClientAssertionType = "urn:ietf:params:oauth:client-assertion-type:jwt-bearer";
    public static readonly TimeSpan MaxAssertionLifetime = TimeSpan.FromMinutes(5);
    private readonly JsonWebTokenHandler _handler = new();

    public Uri TokenEndpoint => new(node.IntegrationBaseUrl, "/verification/v1/token");

    public async Task<IReadOnlyList<VerifierView>> ListAsync(CancellationToken cancellationToken) =>
        (await unitOfWork.Session.Query<Verifier>().OrderBy(v => v.Name).ToListAsync(cancellationToken))
        .Select(v => new VerifierView(v.Id, v.ClientId, v.Name, v.ClaimSet, v.Active, v.CreatedAt)).ToList();

    public async Task<VerifierView> RegisterAsync(string clientId, string name, string claimSet, string publicJwkJson, string actor, CancellationToken cancellationToken)
    {
        if (!ClaimSets.Exists(claimSet))
        {
            throw ServiceProblemException.Invalid("claim-set", $"unknown claim set '{claimSet}'");
        }

        JsonWebKey key;
        try
        {
            key = new JsonWebKey(publicJwkJson);
        }
        catch (ArgumentException)
        {
            throw ServiceProblemException.Invalid("jwk", "public key must be a JWK");
        }

        if (key.HasPrivateKey || key.Kty != "RSA")
        {
            throw ServiceProblemException.Invalid("jwk", "register a public RSA key only");
        }

        var session = unitOfWork.Session;
        if (await session.Query<Verifier>().AnyAsync(v => v.ClientId == clientId, cancellationToken))
        {
            throw ServiceProblemException.Conflict("client-id", "client id already registered");
        }

        var verifier = Verifier.Create(Guid.CreateVersion7(), clientId, name, claimSet, publicJwkJson, timeProvider.GetUtcNow());
        await session.SaveAsync(verifier, cancellationToken);
        await audit.AppendAsync(session, new AuditEntry(actor, "verifier.registered", AuditOutcomes.Succeeded, TargetType: nameof(Verifier), TargetId: clientId, Reason: claimSet), cancellationToken);
        return new VerifierView(verifier.Id, verifier.ClientId, verifier.Name, verifier.ClaimSet, verifier.Active, verifier.CreatedAt);
    }

    public async Task<(string? AccessToken, string? Error)> ExchangeAsync(string? assertionType, string? assertion, CancellationToken cancellationToken)
    {
        if (assertionType != ClientAssertionType || string.IsNullOrEmpty(assertion))
        {
            return (null, "invalid_client");
        }

        JsonWebToken unverified;
        try
        {
            unverified = new JsonWebToken(assertion);
        }
        catch (ArgumentException)
        {
            return (null, "invalid_client");
        }

        var clientId = unverified.Issuer;
        var session = unitOfWork.Session;
        var verifier = await session.Query<Verifier>().SingleOrDefaultAsync(v => v.ClientId == clientId && v.Active, cancellationToken);
        if (verifier is null)
        {
            await DenyAsync(clientId, "unknown or inactive verifier", cancellationToken);
            return (null, "invalid_client");
        }

        var result = await _handler.ValidateTokenAsync(assertion, new TokenValidationParameters
        {
            ValidIssuer = clientId,
            ValidAudience = TokenEndpoint.ToString(),
            IssuerSigningKey = new JsonWebKey(verifier.PublicJwk),
            ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
            RequireExpirationTime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
            LifetimeValidator = (notBefore, expires, _, _) =>
            {
                var now = timeProvider.GetUtcNow().UtcDateTime;
                return expires is not null && now <= expires.Value.AddSeconds(30) && expires.Value - now <= MaxAssertionLifetime
                    && (notBefore is null || now.AddSeconds(30) >= notBefore.Value);
            },
        });
        if (!result.IsValid || unverified.Subject != clientId || string.IsNullOrEmpty(unverified.Id)
            || !await replayGuard.TryUseAsync($"{clientId}|{unverified.Id}", new DateTimeOffset(unverified.ValidTo, TimeSpan.Zero), cancellationToken))
        {
            await DenyAsync(clientId, "client assertion rejected", cancellationToken);
            return (null, "invalid_client");
        }

        await audit.AppendAsync(session, new AuditEntry($"verifier:{clientId}", "verifier.token-issued", AuditOutcomes.Succeeded, ActorRole: Roles.Verifier), cancellationToken);
        var token = tokens.Issue($"verifier:{clientId}", node.CountryValue, Roles.Verifier, Roles.PermissionsOf(Roles.Verifier), new Dictionary<string, object> { [VntiClaims.ClaimSet] = verifier.ClaimSet });
        return (token, null);
    }

    public async Task<VerificationResult> CheckAsync(string verifierSubject, string claimSet, VerificationRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.DocumentNumber) || string.IsNullOrWhiteSpace(request.IssuingCountry))
        {
            throw ServiceProblemException.Invalid("document", "document number and issuing country are required");
        }

        var session = unitOfWork.Session;
        var now = timeProvider.GetUtcNow();
        var lookup = caseStatus.Protector.Lookup(request.DocumentNumber);
        var country = request.IssuingCountry.Trim().ToUpperInvariant();
        var candidates = await session.Query<Authorisation>()
            .Where(a => a.DocumentNumberLookup == lookup && a.DocumentIssuingCountry == country)
            .OrderByDescending(a => a.ValidUntil)
            .ToListAsync(cancellationToken);
        // An authorisation with visa effect answers before a lane enrolment (ADR-033 R4).
        var current = candidates.Where(a => a.Status == AuthorisationStatus.Active && a.ValidFrom <= now && a.ValidUntil > now)
            .OrderByDescending(a => a.VisaEffect).FirstOrDefault();
        var relink = candidates.FirstOrDefault(a => a.Status == AuthorisationStatus.RequiresRelink);

        VerificationResult answer;
        if (current is null)
        {
            var result = claimSet == ClaimSets.Border && relink is not null ? "requires-relink" : "not-authorised";
            answer = new VerificationResult(result, null, null, null, null, now);
        }
        else
        {
            // ADR-040: a spent entry allowance answers before everything but a lane enrolment.
            int? used = current.MaxEntries is null ? null : await session.Query<MovementEvent>()
                .CountAsync(e => e.AuthorisationId == current.Id && e.Direction == MovementDirection.Entry && e.State == MovementState.Active, cancellationToken);
            var result = !current.VisaEffect ? "lane-enrolment" : used >= current.MaxEntries ? "entries-used" : SvcNationalAuthorisation.IsPending(current) ? "pending-national" : "authorised";
            if (claimSet == ClaimSets.Border)
            {
                var application = await session.GetAsync<DestinationApplication>(current.ApplicationId, cancellationToken);
                answer = new VerificationResult(result, current.ValidUntil, current.AuthorisationNumber, current.ProductCode, caseStatus.ApplicantName(application), now, current.FastTrack, current.VisaEffect, current.NationalReference, current.PartiallyVerified, current.MaxEntries, used);
            }
            else
            {
                answer = new VerificationResult(result, current.ValidUntil, null, null, null, now, EntriesAllowed: current.MaxEntries, EntriesUsed: used);
            }
        }

        if ((current ?? relink) is { } subjectAuthorisation)
        {
            await NoticeAsync(verifierSubject, claimSet, subjectAuthorisation.SubjectId, answer, now, cancellationToken);
        }

        await audit.AppendAsync(session, new AuditEntry(verifierSubject, "authorisation.verified", AuditOutcomes.Succeeded, ActorRole: Roles.Verifier, TargetType: "document-lookup", TargetId: lookup[..16], Reason: answer.Result, Purpose: $"verification:{claimSet}"), cancellationToken);
        return answer;
    }

    /// <summary>Tells the traveller's home service what this verifier received about the traveller (FR-AUD-011), or that the entry is withheld under the destination's law.</summary>
    private Task NoticeAsync(string verifierSubject, string claimSet, string subjectId, VerificationResult answer, DateTimeOffset now, CancellationToken cancellationToken)
    {
        IReadOnlyList<string> fields = answer.AuthorisationNumber is not null
            ? ["authorisation.status", "authorisation.validity", "authorisation.number", "authorisation.product", "applicant.name"]
            : answer.ValidUntil is not null ? ["authorisation.status", "authorisation.validity"] : ["authorisation.status"];
        return RecordDisclosureAsync(verifierSubject, claimSet, subjectId, fields, now, cancellationToken);
    }

    /// <summary>Queues a disclosure log entry for the traveller: recipient, purpose and field names, never values.</summary>
    public async Task RecordDisclosureAsync(string verifierSubject, string claimSet, string subjectId, IReadOnlyList<string> fields, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var clientId = verifierSubject.StartsWith("verifier:", StringComparison.Ordinal) ? verifierSubject["verifier:".Length..] : verifierSubject;
        var name = await unitOfWork.Session.Query<Verifier>().Where(v => v.ClientId == clientId).Select(v => v.Name).FirstOrDefaultAsync(cancellationToken) ?? clientId;
        var notice = new DisclosureNoticeV1(
            subjectId,
            claimSet == ClaimSets.Border ? DisclosureRecipients.Verifier : DisclosureRecipients.Carrier,
            name,
            $"verification:{claimSet}",
            fields,
            now,
            disclosurePolicy.WithheldBasis(claimSet));
        var home = await unitOfWork.Session.Query<DestinationApplication>()
            .Where(a => a.SubjectId == subjectId && a.HomeDeployment != string.Empty)
            .OrderByDescending(a => a.ReceivedAt)
            .Select(a => a.HomeDeployment)
            .FirstOrDefaultAsync(cancellationToken);
        if (home is null)
        {
            // No home service is known for this subject: the audit entry still records the disclosure here.
            return;
        }

        await unitOfWork.Session.EnqueueAsync(home, MessageTypes.DisclosureNotice, MessagePurposes.DisclosureLog, subjectId, notice, now, cancellationToken);
    }

    private Task DenyAsync(string? clientId, string reason, CancellationToken cancellationToken) =>
        audit.AppendAsync(unitOfWork.Session, new AuditEntry($"verifier:{clientId}", "verifier.token-denied", AuditOutcomes.Denied, ActorRole: Roles.Verifier, Reason: reason), cancellationToken);

    public static string SerializeJwk(JsonWebKey key) => JsonSerializer.Serialize(new { kty = key.Kty, n = key.N, e = key.E, kid = key.Kid, alg = key.Alg, use = "sig" });
}
