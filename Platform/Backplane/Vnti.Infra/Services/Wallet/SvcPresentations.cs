using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using NHibernate;
using NHibernate.Linq;
using Vnti.Contracts.Credentials;
using Vnti.Core.Services;
using Vnti.Core.Services.Security;
using Vnti.Infra.Security;

using Vnti.Infra.Security.Tokens;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Assessments;
using Vnti.Infra.Services.Audit;
using Vnti.Infra.Services.Authorisations;
using Vnti.Infra.Services.Exchange;
using Vnti.Infra.Services.Integrations;
using Vnti.Infra.Services.Movement;
using Vnti.Infra.Services.Notifications;
using Vnti.Infra.Services.Payments;
using Vnti.Infra.Services.Reporting;
using Vnti.Infra.Services.Scheduling;
using Vnti.Infra.Services.Trips;
using Vnti.Infra.Settings;

namespace Vnti.Infra.Services.Wallet;

/// <summary>What a verifier gets back for a presentation request: the outcome and only its claim set's claims.</summary>
public sealed record PresentationOutcome(
    Guid Id,
    string Status,
    string? Result,
    DateTimeOffset? ValidUntil,
    string? Destination,
    IReadOnlyDictionary<string, string>? Claims,
    string? Error,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    DateTimeOffset? RespondedAt);

/// <summary>Fetches another member's published Status List Token (ADR-033 R5); public data, verified by the caller.</summary>
public sealed class StatusListFetcher(HttpClient http)
{
    public Task<string> FetchAsync(Uri uri, CancellationToken cancellationToken) => http.GetStringAsync(uri, cancellationToken);
}

/// <summary>A new presentation request: the QR code content and how long it can be answered.</summary>
public sealed record PresentationStart(Guid Id, string AuthorizationRequest, DateTimeOffset ExpiresAt);

/// <summary>
/// OpenID4VP 1.0 verifier run by the node for its registered verifiers (ADR-026, FR-CRE-007, 008, 011).
/// The verifier asks for a request; the wallet scans it and posts the vp_token to the node's response URI;
/// the node checks issuer signature, Key Binding (audience = client id, nonce), the requested claims and the
/// authorisation's current status, then holds the outcome for the verifier to fetch. The DCQL query asks
/// only for the claims of the verifier's registered claim set, and claims outside it are dropped.
/// </summary>
public sealed class SvcPresentations(
    UnitOfWork unitOfWork,
    SvcAudit audit,
    SvcVerification verification,
    CredentialSigner signer,
    FieldProtector protector,
    NodeSettings node,
    ICertificateRoots certificateRoots,
    WalletIssuanceOptions options,
    StatusListFetcher statusLists,
    TimeProvider timeProvider)
{
    public const string ResponsePath = "/oid4vp/response";
    public const string RequestPath = "/oid4vp/request";
    public const string CredentialQueryId = "authorisation";
    public static readonly TimeSpan RequestLifetime = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan Retention = TimeSpan.FromDays(1);
    private static readonly string[] IssuerAlgorithms = ["ES256"];
    private static readonly string[] EncValues = [EcdhEsJwe.A128Gcm, EcdhEsJwe.A256Gcm];
    private static readonly string[] KeyBindingAlgorithms = ["ES256"];

    /// <summary>The selectively disclosable claims each claim set may request. Carriers get status and validity only.</summary>
    public static IReadOnlyList<string> ClaimsFor(string claimSet) => claimSet switch
    {
        ClaimSets.Border => ["authorisation_number", "given_name", "family_name", "document_number", "document_issuing_country"],
        _ => [],
    };

    public string ResponseUri => new Uri(node.PublicBaseUrl, ResponsePath).ToString();

    public async Task<PresentationStart> StartAsync(string verifierSubject, string claimSet, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var session = unitOfWork.Session;
        await session.CreateSQLQuery("DELETE FROM presentation_session WHERE created_at < :cutoff").SetParameter("cutoff", now - Retention).ExecuteUpdateAsync(cancellationToken);
        var state = Token();
        var nonce = Token();
        var request = PresentationSession.Create(Guid.CreateVersion7(), ClientIdOf(verifierSubject), claimSet, Hash(state), nonce, now, now + RequestLifetime);
        var dcql = Openid4Vp.DcqlQuery(CredentialQueryId, CredentialProtocol.AuthorisationVct, ClaimsFor(claimSet));
        string uri;
        if (options.AllowUnsignedPresentationRequests)
        {
            uri = Openid4Vp.AuthorizationRequestUri(ResponseUri, nonce, state, dcql, Openid4Vp.ClientMetadata(IssuerAlgorithms, KeyBindingAlgorithms));
        }
        else
        {
            // ADR-027 decision 8: signed by the node's certificate (x509_hash), encrypted answer to a key made for this request.
            using var encryptionKey = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
            var clientId = Openid4Vp.X509HashClientId(signer.Certificate.Leaf);
            var metadata = Openid4Vp.EncryptedClientMetadata(EcdhEsJwe.PublicJwk(encryptionKey, request.Id.ToString("N")), IssuerAlgorithms, KeyBindingAlgorithms);
            request.AudienceClientId = clientId;
            request.EncryptionKeyProtected = protector.Protect(Convert.ToBase64String(encryptionKey.ExportPkcs8PrivateKey()));
            request.RequestObject = Openid4Vp.SignRequestObject(clientId, ResponseUri, nonce, state, dcql, metadata, now, RequestLifetime, signer.Certificate.Credentials, signer.Certificate.HeaderCopy());
            uri = Openid4Vp.RequestUriLink(clientId, new Uri(node.PublicBaseUrl, $"{RequestPath}/{request.Id:N}").ToString());
        }

        await session.SaveAsync(request, cancellationToken);
        await audit.AppendAsync(session, new AuditEntry(verifierSubject, "presentation.requested", AuditOutcomes.Succeeded, ActorRole: Roles.Verifier, TargetType: nameof(PresentationSession), TargetId: request.Id.ToString(), Purpose: $"verification:{claimSet}"), cancellationToken);
        return new PresentationStart(request.Id, uri, request.ExpiresAt);
    }

    /// <summary>The signed request object for request_uri (RFC 9101 section 5.2), while the request is open.</summary>
    public async Task<string?> RequestObjectAsync(string id, CancellationToken cancellationToken)
    {
        if (!Guid.TryParseExact(id, "N", out var requestId))
        {
            return null;
        }

        var request = await unitOfWork.Session.GetAsync<PresentationSession>(requestId, cancellationToken);
        return request is { RespondedAt: null, RequestObject: { } jwt } && request.ExpiresAt > timeProvider.GetUtcNow() ? jwt : null;
    }

    /// <summary>
    /// The wallet's answer: direct_post.jwt (an ECDH-ES JWE in <paramref name="response"/>, its kid naming the request) or,
    /// for unsigned requests, a plain direct_post. Returns null when accepted, otherwise the OAuth error. A rejected
    /// response still uses up the request (and is committed), so a wallet cannot retry the same state.
    /// </summary>
    public async Task<CredentialException?> RespondAsync(string? response, string? state, string? vpToken, string? error, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var session = unitOfWork.Session;
        PresentationSession? request;
        if (!string.IsNullOrEmpty(response))
        {
            (request, state, vpToken, error) = await DecryptAsync(response, cancellationToken);
        }
        else
        {
            var stateHash = string.IsNullOrEmpty(state) ? null : Hash(state);
            request = stateHash is null ? null : await session.Query<PresentationSession>().SingleOrDefaultAsync(p => p.StateHash == stateHash, cancellationToken);
            if (request is { EncryptionKeyProtected: not null })
            {
                return new CredentialException("invalid_request", "this request needs an encrypted response (direct_post.jwt)");
            }
        }

        if (request is not null)
        {
            await session.LockAsync(request, LockMode.Upgrade, cancellationToken);
        }

        if (request is null || request.RespondedAt is not null || request.ExpiresAt <= now || string.IsNullOrEmpty(state) || Hash(state) != request.StateHash)
        {
            return new CredentialException("invalid_request", "the state is unknown, answered or expired");
        }

        request.RespondedAt = now;
        var actor = $"verifier:{request.VerifierClientId}";
        if (!string.IsNullOrEmpty(error))
        {
            await FailAsync(request, actor, $"wallet: {Truncate(error)}", cancellationToken);
            return null;
        }

        string presentationToken;
        try
        {
            presentationToken = Openid4Vp.ReadVpToken(vpToken, CredentialQueryId);
        }
        catch (CredentialException e)
        {
            await FailAsync(request, actor, e.Code, cancellationToken);
            return e;
        }

        // ADR-033 R5: a credential issued by another member is checked for lane recognition only.
        var (issuedBy, issuer) = PeekIssuer(presentationToken);
        if (issuedBy is not null && !string.Equals(issuedBy, node.CountryValue, StringComparison.OrdinalIgnoreCase))
        {
            return await RespondForeignAsync(request, actor, presentationToken, issuedBy.ToUpperInvariant(), issuer, now, cancellationToken);
        }

        VerifiedPresentation verified;
        try
        {
            var presentation = presentationToken;
            verified = await CredentialVerifier.VerifyPresentationAsync(
                presentation, signer.OwnTrust(certificateRoots.For(node.CountryValue, CertificatePurposeNames.Credential)), signer.CredentialIssuer, CredentialProtocol.AuthorisationVct, request.AudienceClientId ?? Openid4Vp.ClientIdFor(ResponseUri), request.Nonce, now);
        }
        catch (CredentialException e)
        {
            await FailAsync(request, actor, e.Code, cancellationToken);
            return e;
        }

        var authorisation = verified.Status is { } status && status.Uri == signer.StatusListUri
            ? await session.Query<Authorisation>().SingleOrDefaultAsync(a => a.StatusListIndex == status.Index, cancellationToken)
            : null;
        if (authorisation is null)
        {
            await FailAsync(request, actor, "unknown-status-reference", cancellationToken);
            return new CredentialException("invalid_request", "the credential does not reference this issuer's status list");
        }

        var result = authorisation.Status switch
        {
            AuthorisationStatus.Active when authorisation.ValidFrom <= now && authorisation.ValidUntil > now && !authorisation.VisaEffect => "lane-enrolment",
            AuthorisationStatus.Active when authorisation.ValidFrom <= now && authorisation.ValidUntil > now && SvcNationalAuthorisation.IsPending(authorisation) => "pending-national",
            AuthorisationStatus.Active when authorisation.ValidFrom <= now && authorisation.ValidUntil > now => "authorised",
            AuthorisationStatus.RequiresRelink when request.ClaimSet == ClaimSets.Border => "requires-relink",
            _ => "not-authorised",
        };
        var allowed = ClaimsFor(request.ClaimSet);
        var claims = verified.Disclosed
            .Where(c => allowed.Contains(c.Key) && c.Value is JsonValue)
            .ToDictionary(c => c.Key, c => c.Value!.ToString());
        var outcome = new StoredOutcome(result, verified.ValidUntil, verified.Visible.TryGetValue("destination", out var d) ? d?.ToString() : null, claims);
        request.Status = "completed";
        request.OutcomeProtected = protector.Protect(JsonSerializer.Serialize(outcome));

        IReadOnlyList<string> fields = ["authorisation.status", "authorisation.validity", .. claims.Keys.Order().Select(k => $"credential.{k}")];
        await verification.RecordDisclosureAsync(actor, request.ClaimSet, authorisation.SubjectId, fields, now, cancellationToken);
        await audit.AppendAsync(session, new AuditEntry(actor, "presentation.verified", AuditOutcomes.Succeeded, ActorRole: Roles.Verifier, TargetType: nameof(Authorisation), TargetId: authorisation.Id.ToString(), Reason: result, Purpose: $"verification:{request.ClaimSet}"), cancellationToken);
        return null;
    }

    /// <summary>
    /// Lane recognition (ADR-033 R5): a lane credential from member Y is accepted at this country's lanes only
    /// when Y is in the recognition list, it verifies against Y's credential CA (the leaf names the issuer),
    /// it carries fast_track, and Y's own published status list says valid. The answer never means
    /// authorised to enter this country (A76); no subject id exists here, so only the audit records it.
    /// </summary>
    private async Task<CredentialException?> RespondForeignAsync(PresentationSession request, string actor, string presentation, string issuedBy, string? issuer, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var roots = certificateRoots.For(issuedBy, CertificatePurposeNames.Credential);
        if (!node.Programme.RecognisesLanesOf(issuedBy) || roots.Count == 0 || issuer is null)
        {
            await CompleteForeignAsync(request, actor, "not-recognised", null, issuedBy, [], cancellationToken);
            return null;
        }

        var trust = IssuerTrust.FromRoots(roots);
        VerifiedPresentation verified;
        try
        {
            verified = await CredentialVerifier.VerifyPresentationAsync(
                presentation, trust, issuer, CredentialProtocol.AuthorisationVct, request.AudienceClientId ?? Openid4Vp.ClientIdFor(ResponseUri), request.Nonce, now);
        }
        catch (CredentialException e)
        {
            await FailAsync(request, actor, e.Code, cancellationToken);
            return e;
        }

        var fastTrack = verified.Visible.TryGetValue("fast_track", out var ft) && ft is JsonValue v && v.TryGetValue<bool>(out var on) && on;
        var expectedStatusUri = issuer + CredentialSigner.StatusListPath;
        if (verified.Status is not { } status || status.Uri != expectedStatusUri)
        {
            await FailAsync(request, actor, "unknown-status-reference", cancellationToken);
            return new CredentialException("invalid_request", "the credential does not reference its issuer's status list");
        }

        string result;
        if (!fastTrack || verified.ValidUntil is { } until && until <= now)
        {
            result = "not-lane-eligible";
        }
        else
        {
            TokenStatus? state;
            try
            {
                var token = await statusLists.FetchAsync(new Uri(expectedStatusUri), cancellationToken);
                var snapshot = await StatusListToken.ReadAsync(token, trust, expectedStatusUri, now, issuer);
                state = snapshot.IsExpired(now) ? null : snapshot.StatusOf(status.Index);
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or CredentialException)
            {
                state = null;
            }

            // Status unknown is never valid (FR-CRE-009): the officer decides without the lane.
            result = state switch
            {
                TokenStatus.Valid => "lane-recognised",
                null => "status-unavailable",
                _ => "not-lane-eligible",
            };
        }

        var allowed = ClaimsFor(request.ClaimSet);
        var claims = verified.Disclosed.Where(c => allowed.Contains(c.Key) && c.Value is JsonValue).ToDictionary(c => c.Key, c => c.Value!.ToString());
        await CompleteForeignAsync(request, actor, result, verified.ValidUntil, issuedBy, claims, cancellationToken);
        return null;
    }

    private async Task CompleteForeignAsync(PresentationSession request, string actor, string result, DateTimeOffset? validUntil, string issuedBy, Dictionary<string, string> claims, CancellationToken cancellationToken)
    {
        request.Status = "completed";
        request.OutcomeProtected = protector.Protect(JsonSerializer.Serialize(new StoredOutcome(result, validUntil, issuedBy, claims)));
        await audit.AppendAsync(unitOfWork.Session, new AuditEntry(actor, "presentation.verified", AuditOutcomes.Succeeded, ActorRole: Roles.Verifier, TargetType: "foreign-credential", TargetId: issuedBy, Reason: result, Purpose: $"verification:{request.ClaimSet}"), cancellationToken);
    }

    /// <summary>The issuing country (destination claim) and iss of an SD-JWT VC, read before verification only to pick the trust.</summary>
    private static (string? Country, string? Issuer) PeekIssuer(string presentation)
    {
        try
        {
            var jwt = presentation.Split('~')[0];
            var payload = JsonNode.Parse(Microsoft.IdentityModel.Tokens.Base64UrlEncoder.Decode(jwt.Split('.')[1])) as JsonObject;
            return (payload?["destination"]?.GetValue<string>(), payload?["iss"]?.GetValue<string>());
        }
        catch (Exception e) when (e is FormatException or JsonException or InvalidOperationException or IndexOutOfRangeException or ArgumentException)
        {
            return (null, null);
        }
    }

    /// <summary>The outcome, for the verifier that created the request only.</summary>
    public async Task<PresentationOutcome> GetAsync(string verifierSubject, Guid id, CancellationToken cancellationToken)
    {
        var request = await unitOfWork.Session.GetAsync<PresentationSession>(id, cancellationToken);
        if (request is null || request.VerifierClientId != ClientIdOf(verifierSubject))
        {
            throw ServiceProblemException.NotFound("presentation request");
        }

        var outcome = request.OutcomeProtected is { } p ? JsonSerializer.Deserialize<StoredOutcome>(protector.Unprotect(p)) : null;
        var status = request.Status == "pending" && request.ExpiresAt <= timeProvider.GetUtcNow() ? "expired" : request.Status;
        return new PresentationOutcome(request.Id, status, outcome?.Result, outcome?.ValidUntil, outcome?.Destination, outcome?.Claims, request.Error, request.CreatedAt, request.ExpiresAt, request.RespondedAt);
    }

    private async Task FailAsync(PresentationSession request, string actor, string reason, CancellationToken cancellationToken)
    {
        request.Status = "failed";
        request.Error = reason;
        await audit.AppendAsync(unitOfWork.Session, new AuditEntry(actor, "presentation.failed", AuditOutcomes.Denied, ActorRole: Roles.Verifier, TargetType: nameof(PresentationSession), TargetId: request.Id.ToString(), Reason: reason), cancellationToken);
    }

    private async Task<(PresentationSession? Request, string? State, string? VpToken, string? Error)> DecryptAsync(string response, CancellationToken cancellationToken)
    {
        try
        {
            var kid = System.Text.Json.Nodes.JsonNode.Parse(Microsoft.IdentityModel.Tokens.Base64UrlEncoder.Decode(response.Split('.')[0]))?["kid"]?.GetValue<string>();
            var request = Guid.TryParseExact(kid, "N", out var id) ? await unitOfWork.Session.GetAsync<PresentationSession>(id, cancellationToken) : null;
            if (request?.EncryptionKeyProtected is not { } protectedKey)
            {
                return (null, null, null, null);
            }

            using var key = ECDiffieHellman.Create();
            key.ImportPkcs8PrivateKey(Convert.FromBase64String(protector.Unprotect(protectedKey)), out _);
            var payload = System.Text.Json.Nodes.JsonNode.Parse(EcdhEsJwe.Decrypt(response, key, EncValues, kid).Plaintext) as System.Text.Json.Nodes.JsonObject;
            return (request, payload?["state"]?.GetValue<string>(), payload?["vp_token"]?.ToJsonString(), payload?["error"]?.GetValue<string>());
        }
        catch (Exception e) when (e is CredentialException or FormatException or JsonException or InvalidOperationException or CryptographicException)
        {
            return (null, null, null, null);
        }
    }

    private sealed record StoredOutcome(string Result, DateTimeOffset? ValidUntil, string? Destination, Dictionary<string, string> Claims);

    private static string ClientIdOf(string verifierSubject) =>
        verifierSubject.StartsWith("verifier:", StringComparison.Ordinal) ? verifierSubject["verifier:".Length..] : verifierSubject;

    private static string Truncate(string value) => value.Length <= 64 ? value : value[..64];

    private static string Token() => Microsoft.IdentityModel.Tokens.Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));

    private static string Hash(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
