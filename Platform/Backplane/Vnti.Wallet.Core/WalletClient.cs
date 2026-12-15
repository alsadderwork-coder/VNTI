using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.IdentityModel.Tokens;
using Vnti.Credentials;

namespace Vnti.Wallet.Core;

/// <summary>Wallet behaviour that differs between development and production.</summary>
public sealed record WalletOptions
{
    /// <summary>Plain http issuers and response URIs are refused unless this is set (the local pilot stack only).</summary>
    public bool AllowHttp { get; init; }
}

/// <summary>
/// Where the wallet finds the X.509 trust anchors of a credential issuer (ADR-027): pinned in the app build
/// for production, fetched from the Hub's published trust list in the pilot.
/// </summary>
public interface ITrustAnchors
{
    Task<IReadOnlyList<System.Security.Cryptography.X509Certificates.X509Certificate2>> CredentialRootsAsync(string credentialIssuer, CancellationToken ct);
}

/// <summary>Fixed anchors per credential issuer.</summary>
public sealed class StaticTrustAnchors(IReadOnlyDictionary<string, IReadOnlyList<System.Security.Cryptography.X509Certificates.X509Certificate2>> roots) : ITrustAnchors
{
    public Task<IReadOnlyList<System.Security.Cryptography.X509Certificates.X509Certificate2>> CredentialRootsAsync(string credentialIssuer, CancellationToken ct) =>
        Task.FromResult(roots.TryGetValue(credentialIssuer, out var r) ? r : (IReadOnlyList<System.Security.Cryptography.X509Certificates.X509Certificate2>)[]);
}

/// <summary>A verifier's request, matched against the wallet's credentials, for the traveller to approve or decline.</summary>
/// <param name="Request">The parsed OpenID4VP request.</param>
/// <param name="Verifier">The response URI's origin: under the redirect_uri prefix this is the only verifier identity there is, so the app shows it.</param>
/// <param name="Candidates">Credentials of the requested type; those from the verifier's own origin first.</param>
public sealed record PresentationPlan(PresentationRequest Request, string Verifier, IReadOnlyList<StoredCredential> Candidates);

/// <summary>
/// The traveller wallet's flows (ADR-026). Issuance: OpenID4VCI 1.0 pre-authorised code (metadata, token, nonce,
/// jwt proof with a fresh P-256 key per credential, credential), then the credential is verified against the
/// issuer's keys and its key binding before it is stored. Presentation: OpenID4VP 1.0 with the redirect_uri
/// prefix and direct_post; the wallet discloses only claims the request asks for and the traveller approved.
/// </summary>
public sealed class WalletClient(HttpClient http, IHolderKeyStore keys, ICredentialStore credentials, ITrustAnchors anchors, TimeProvider time, WalletOptions options)
{
    /// <summary>Receives the credential a destination offers (a scanned QR code or an opened link).</summary>
    public async Task<StoredCredential> ReceiveOfferAsync(string offerLink, CancellationToken ct)
    {
        var (offer, offerUri) = CredentialOffer.ParseLink(offerLink);
        offer ??= CredentialOffer.Parse(await GetStringAsync(offerUri!, ct));
        RequireAllowedUri(offer.CredentialIssuer);

        var issuerMetadata = await GetJsonAsync(WellKnown(offer.CredentialIssuer, "openid-credential-issuer"), ct);
        if (issuerMetadata["credential_issuer"]?.GetValue<string>() != offer.CredentialIssuer)
        {
            throw new WalletException("invalid_issuer_metadata", "the metadata names another credential issuer");
        }

        var (configurationId, vct) = offer.CredentialConfigurationIds
            .Select(id => (Id: id, Config: issuerMetadata["credential_configurations_supported"]?[id]))
            .Where(c => c.Config?["format"]?.GetValue<string>() == CredentialProtocol.SdJwtVcFormat && c.Config["vct"] is not null)
            .Select(c => (c.Id, c.Config!["vct"]!.GetValue<string>()))
            .FirstOrDefault();
        if (configurationId is null)
        {
            throw new WalletException("unsupported_credential_format", "the offer has no dc+sd-jwt credential this wallet can hold");
        }

        var authorizationServer = issuerMetadata["authorization_servers"] is JsonArray { Count: > 0 } servers ? servers[0]!.GetValue<string>() : offer.CredentialIssuer;
        RequireAllowedUri(authorizationServer);
        var asMetadata = await GetJsonAsync(WellKnown(authorizationServer, "oauth-authorization-server"), ct);
        if (asMetadata["issuer"]?.GetValue<string>() != authorizationServer)
        {
            throw new WalletException("invalid_issuer_metadata", "the authorisation server metadata names another issuer");
        }

        var tokenEndpoint = Endpoint(asMetadata, "token_endpoint");
        var credentialEndpoint = Endpoint(issuerMetadata, "credential_endpoint");

        var token = await PostAsync(tokenEndpoint, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = CredentialProtocol.PreAuthorizedCodeGrant,
            ["pre-authorized_code"] = offer.PreAuthorizedCode,
        }), null, ct);
        var accessToken = token["access_token"]?.GetValue<string>() ?? throw new WalletException("invalid_token_response", "no access_token");

        // OpenID4VCI 1.0 section 7: the c_nonce comes from the nonce endpoint when the issuer has one.
        var nonce = issuerMetadata["nonce_endpoint"] is not null
            ? (await PostAsync(Endpoint(issuerMetadata, "nonce_endpoint"), null, null, ct))["c_nonce"]?.GetValue<string>()
            : null;
        if (nonce is null)
        {
            throw new WalletException("invalid_nonce_response", "the issuer gave no c_nonce");
        }

        var keyId = Guid.NewGuid().ToString("N");
        using var holder = await keys.CreateAsync(keyId, ct);
        try
        {
            var request = new JsonObject
            {
                ["credential_configuration_id"] = configurationId,
                ["proofs"] = new JsonObject { ["jwt"] = new JsonArray(Holder.CreateProof(holder, offer.CredentialIssuer, nonce, time.GetUtcNow())) },
            };
            var response = await PostAsync(credentialEndpoint, JsonContent.Create(request), accessToken, ct);
            var sdJwt = response["credentials"] is JsonArray { Count: 1 } issued && issued[0]?["credential"] is JsonValue v && v.TryGetValue<string>(out var c)
                ? c
                : throw new WalletException("invalid_credential_response", "expected exactly one credential");

            var verified = await CredentialVerifier.VerifyIssuedAsync(sdJwt, await IssuerKeysAsync(offer.CredentialIssuer, ct), offer.CredentialIssuer, vct, time.GetUtcNow());
            if (verified.HolderThumbprint != EcJwk.Thumbprint(EcJwk.PublicJwk(holder)))
            {
                throw new WalletException("invalid_credential", "the credential is bound to another key");
            }

            var stored = new StoredCredential(Guid.NewGuid(), offer.CredentialIssuer, vct, sdJwt, keyId, time.GetUtcNow(), verified.Claims.ValidUntil, Holder.DisclosableClaims(sdJwt));
            await credentials.SaveAsync(stored, ct);
            return stored;
        }
        catch (CredentialException e)
        {
            await keys.DeleteAsync(keyId, CancellationToken.None);
            throw new WalletException(e.Code, e.Message);
        }
        catch
        {
            await keys.DeleteAsync(keyId, CancellationToken.None);
            throw;
        }
    }

    /// <summary>Reads a verifier's request (a scanned QR code or an opened link) and finds the credentials that can answer it.</summary>
    public async Task<PresentationPlan> PreparePresentationAsync(string requestLink, CancellationToken ct)
    {
        PresentationRequest request;
        try
        {
            request = Openid4Vp.ParseAuthorizationRequest(requestLink);
        }
        catch (CredentialException e)
        {
            throw new WalletException(e.Code, e.Message);
        }

        RequireAllowedUri(request.ResponseUri);
        var verifier = new Uri(request.ResponseUri).GetLeftPart(UriPartial.Authority);
        var candidates = (await credentials.ListAsync(ct))
            .Where(c => c.Vct == request.Vct && (c.ValidUntil is null || c.ValidUntil > time.GetUtcNow()))
            .OrderByDescending(c => new Uri(c.Issuer).GetLeftPart(UriPartial.Authority) == verifier)
            .ThenByDescending(c => c.ReceivedAt)
            .ToList();
        return new PresentationPlan(request, verifier, candidates);
    }

    /// <summary>
    /// Answers the request with the chosen credential, disclosing only the approved claims. Approving a claim the
    /// request did not ask for, or one the credential cannot disclose, is refused rather than silently sent.
    /// </summary>
    public async Task PresentAsync(PresentationPlan plan, StoredCredential credential, IReadOnlyCollection<string> approvedClaims, CancellationToken ct)
    {
        if (!plan.Candidates.Contains(credential))
        {
            throw new WalletException("invalid_request", "the credential does not answer this request");
        }

        if (approvedClaims.FirstOrDefault(c => !plan.Request.RequestedClaims.Contains(c) || !credential.DisclosableClaims.Contains(c)) is { } extra)
        {
            throw new WalletException("invalid_request", $"{extra} was not requested or cannot be disclosed");
        }

        using var holder = await keys.GetAsync(credential.KeyId, ct);
        var presentation = Holder.Present(credential.SdJwt, approvedClaims, holder, plan.Request.ClientId, plan.Request.Nonce, time.GetUtcNow());
        await PostAsync(plan.Request.ResponseUri, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["state"] = plan.Request.State,
            ["vp_token"] = Openid4Vp.VpToken(plan.Request.CredentialQueryId, presentation),
        }), null, ct);
    }

    /// <summary>Tells the verifier the traveller declined (OpenID4VP error access_denied), so it stops waiting.</summary>
    public Task DeclineAsync(PresentationPlan plan, CancellationToken ct) =>
        PostAsync(plan.Request.ResponseUri, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["state"] = plan.Request.State,
            ["error"] = "access_denied",
        }), null, ct);

    /// <summary>Removes a credential and its holder key.</summary>
    public async Task RemoveAsync(StoredCredential credential, CancellationToken ct)
    {
        await credentials.DeleteAsync(credential.Id, ct);
        await keys.DeleteAsync(credential.KeyId, ct);
    }

    /// <summary>
    /// The well-known URI for an identifier with an optional path (RFC 8414 section 3.1, OpenID4VCI 1.0 section
    /// 12.2.2, SD-JWT VC issuer metadata): the well-known segment goes between the authority and the path.
    /// </summary>
    public static string WellKnown(string identifier, string suffix)
    {
        var uri = new Uri(identifier);
        return $"{uri.GetLeftPart(UriPartial.Authority)}/.well-known/{suffix}{uri.AbsolutePath.TrimEnd('/')}";
    }

    /// <summary>The issuer's pinned X.509 anchors, plus its published keys for credentials signed before ADR-027.</summary>
    private async Task<IssuerTrust> IssuerKeysAsync(string issuer, CancellationToken ct) =>
        IssuerTrust.FromRoots(await anchors.CredentialRootsAsync(issuer, ct), await PublishedKeysAsync(issuer, ct));

    private async Task<IEnumerable<SecurityKey>> PublishedKeysAsync(string issuer, CancellationToken ct)
    {
        var metadata = await GetJsonAsync(WellKnown(issuer, "jwt-vc-issuer"), ct);
        if (metadata["issuer"]?.GetValue<string>() != issuer)
        {
            throw new WalletException("invalid_issuer_metadata", "the key metadata names another issuer");
        }

        var jwks = metadata["jwks"] is JsonObject inline ? inline.ToJsonString() : await GetStringAsync(Endpoint(metadata, "jwks_uri"), ct);
        // Only keys without an X.509 chain: keys that carry x5c are trusted through the anchors, never through this document.
        return new JsonWebKeySet(jwks).Keys.Where(k => k.X5c.Count == 0).SelectMany(k => new JsonWebKeySet { Keys = { k } }.GetSigningKeys());
    }

    private string Endpoint(JsonObject metadata, string name)
    {
        var value = metadata[name]?.GetValue<string>() ?? throw new WalletException("invalid_issuer_metadata", $"{name} is missing");
        RequireAllowedUri(value);
        return value;
    }

    private void RequireAllowedUri(string value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || !(uri.Scheme == Uri.UriSchemeHttps || (options.AllowHttp && uri.Scheme == Uri.UriSchemeHttp)))
        {
            throw new WalletException("insecure_endpoint", $"{value} is not an https URI");
        }
    }

    private async Task<string> GetStringAsync(string uri, CancellationToken ct)
    {
        RequireAllowedUri(uri);
        using var response = await http.GetAsync(uri, ct);
        if (!response.IsSuccessStatusCode)
        {
            throw new WalletException("server_error", $"GET {uri} returned {(int)response.StatusCode}");
        }

        return await response.Content.ReadAsStringAsync(ct);
    }

    private async Task<JsonObject> GetJsonAsync(string uri, CancellationToken ct) =>
        ReadObject(await GetStringAsync(uri, ct), uri);

    private async Task<JsonObject> PostAsync(string uri, HttpContent? content, string? accessToken, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, uri) { Content = content };
        if (accessToken is not null)
        {
            request.Headers.Authorization = new("Bearer", accessToken);
        }

        using var response = await http.SendAsync(request, ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
        {
            var error = TryReadObject(body);
            throw new WalletException(
                error?["error"]?.GetValue<string>() ?? "server_error",
                error?["error_description"]?.GetValue<string>() ?? $"POST {uri} returned {(int)response.StatusCode}");
        }

        return body.Length == 0 ? [] : ReadObject(body, uri);
    }

    private static JsonObject ReadObject(string body, string uri) =>
        TryReadObject(body) ?? throw new WalletException("server_error", $"{uri} did not return a JSON object");

    private static JsonObject? TryReadObject(string body)
    {
        try
        {
            return JsonNode.Parse(body) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

/// <summary>
/// Pilot anchors: the Hub's published list of credential issuers and their country CAs (GET /wallet/trust-anchors),
/// read once and cached. A production build pins the anchors instead (<see cref="StaticTrustAnchors"/>).
/// </summary>
public sealed class HubTrustAnchors(HttpClient http, Uri hubBaseUrl) : ITrustAnchors
{
    private Dictionary<string, IReadOnlyList<System.Security.Cryptography.X509Certificates.X509Certificate2>>? _cache;

    public async Task<IReadOnlyList<System.Security.Cryptography.X509Certificates.X509Certificate2>> CredentialRootsAsync(string credentialIssuer, CancellationToken ct)
    {
        if (_cache is null || !_cache.ContainsKey(credentialIssuer))
        {
            var document = JsonNode.Parse(await http.GetStringAsync(new Uri(hubBaseUrl, "/wallet/trust-anchors"), ct));
            _cache = (document?["issuers"] as JsonArray ?? [])
                .OfType<JsonObject>()
                .ToDictionary(
                    i => i["credentialIssuer"]!.GetValue<string>(),
                    i => (IReadOnlyList<System.Security.Cryptography.X509Certificates.X509Certificate2>)(i["certificates"] as JsonArray ?? [])
                        .Select(c => System.Security.Cryptography.X509Certificates.X509CertificateLoader.LoadCertificate(Convert.FromBase64String(c!.GetValue<string>())))
                        .ToList(),
                    StringComparer.Ordinal);
        }

        return _cache.TryGetValue(credentialIssuer, out var roots) ? roots : [];
    }
}
