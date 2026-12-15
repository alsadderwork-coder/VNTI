using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using NHibernate;
using NHibernate.Linq;
using Vnti.Core.Domain.Audit;
using Vnti.Core.Domain.Authorisations;
using Vnti.Core.Services;
using Vnti.Core.Services.Security;
using Vnti.Credentials;
using Vnti.Infra.Audit;
using Vnti.Infra.Persistence;
using Vnti.Infra.Security;

using Vnti.Infra.Security.Tokens;

namespace Vnti.Infra.Services.Node;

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

        VerifiedPresentation verified;
        try
        {
            var presentation = Openid4Vp.ReadVpToken(vpToken, CredentialQueryId);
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
