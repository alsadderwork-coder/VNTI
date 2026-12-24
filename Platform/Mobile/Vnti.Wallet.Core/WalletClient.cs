using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.IdentityModel.Tokens;
using Vnti.Contracts.Credentials;

namespace Vnti.Wallet.Core;

/// <summary>Wallet behaviour that differs between development and production.</summary>
public sealed record WalletOptions
{
    /// <summary>Plain http issuers and response URIs are refused unless this is set (the local pilot stack only).</summary>
    public bool AllowHttp { get; init; }

    /// <summary>Client id for the authorisation code flow when no wallet provider attests one.</summary>
    public string ClientId { get; init; } = "vnti-wallet-android";

    /// <summary>Where the browser tab returns after sign-in; registered with each node (ADR-027).</summary>
    public string RedirectUri { get; init; } = "vnti://oid4vci/callback";

    /// <summary>
    /// The traveller's home country (ADR-031): its traveller service signs the traveller in when an issuer asks.
    /// Sent as home_country in the pushed authorisation request; read at each call, so a change in settings applies at once.
    /// </summary>
    public Func<string?>? HomeCountry { get; init; }
}

/// <summary>
/// Where the wallet finds the X.509 trust anchors of a credential issuer (ADR-027): pinned in the app build
/// for production, fetched from the home service's published trust list in the pilot.
/// </summary>
public interface ITrustAnchors
{
    Task<IReadOnlyList<System.Security.Cryptography.X509Certificates.X509Certificate2>> CredentialRootsAsync(string credentialIssuer, CancellationToken ct);

    /// <summary>Roots a verifier's request object certificate must chain to (ADR-027: the participating countries' CAs).</summary>
    Task<IReadOnlyList<System.Security.Cryptography.X509Certificates.X509Certificate2>> VerifierRootsAsync(CancellationToken ct);
}

/// <summary>Fixed anchors per credential issuer.</summary>
public sealed class StaticTrustAnchors(IReadOnlyDictionary<string, IReadOnlyList<System.Security.Cryptography.X509Certificates.X509Certificate2>> roots) : ITrustAnchors
{
    public Task<IReadOnlyList<System.Security.Cryptography.X509Certificates.X509Certificate2>> CredentialRootsAsync(string credentialIssuer, CancellationToken ct) =>
        Task.FromResult(roots.TryGetValue(credentialIssuer, out var r) ? r : (IReadOnlyList<System.Security.Cryptography.X509Certificates.X509Certificate2>)[]);

    public Task<IReadOnlyList<System.Security.Cryptography.X509Certificates.X509Certificate2>> VerifierRootsAsync(CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<System.Security.Cryptography.X509Certificates.X509Certificate2>>(roots.Values.SelectMany(r => r).ToList());
}

/// <summary>A verifier's request, matched against the wallet's credentials, for the traveller to approve or decline.</summary>
/// <param name="Request">The parsed OpenID4VP request.</param>
/// <param name="Verifier">The response URI's origin: under the redirect_uri prefix this is the only verifier identity there is, so the app shows it.</param>
/// <param name="Candidates">Credentials of the requested type; those from the verifier's own origin first.</param>
public sealed record PresentationPlan(PresentationRequest Request, string Verifier, IReadOnlyList<StoredCredential> Candidates);

/// <summary>
/// One authorisation code flow in progress (ADR-027): the app opens <see cref="AuthorizationUrl"/> in a browser
/// tab and hands the redirect back to <see cref="WalletClient.CompleteAuthorizationAsync"/>. Holds the flow's keys.
/// </summary>
public sealed class AuthorizationSession : IDisposable
{
    internal AuthorizationSession(string authorizationUrl, string state, string codeVerifier, IssuerContext issuer, PreparedKeys keys, ECDsa dpopKey)
    {
        AuthorizationUrl = authorizationUrl;
        State = state;
        CodeVerifier = codeVerifier;
        Issuer = issuer;
        Keys = keys;
        DpopKey = dpopKey;
    }

    public string AuthorizationUrl { get; }

    public string State { get; }

    /// <summary>The callback URI the browser returns to; the app listens on it.</summary>
    public string RedirectUri => Issuer.RedirectUri;

    internal string CodeVerifier { get; }

    internal IssuerContext Issuer { get; }

    internal PreparedKeys Keys { get; }

    internal ECDsa DpopKey { get; }

    public void Dispose()
    {
        Keys.Dispose();
        DpopKey.Dispose();
    }
}

internal sealed record IssuerContext(string CredentialIssuer, string AuthorizationServer, string ConfigurationId, string Vct, string Scope, string TokenEndpoint, string CredentialEndpoint, string NonceEndpoint, string? ParEndpoint, string? AuthorizationEndpoint, string RedirectUri);

/// <summary>The holder key, and when a wallet provider is configured, the flow's instance key and its attestations.</summary>
internal sealed record PreparedKeys(string HolderKeyId, ECDsa Holder, string? InstanceKeyId, ECDsa? Instance, Attestations? Attestations) : IDisposable
{
    public void Dispose()
    {
        Holder.Dispose();
        Instance?.Dispose();
    }
}

/// <summary>
/// The traveller wallet's flows (ADR-026, ADR-027). Issuance follows OpenID4VCI 1.0 with the HAIP 1.0 profile:
/// the authorisation code flow (PAR, PKCE S256, sign-in at the home service in a browser tab), or a pre-authorised code
/// with the transaction code the traveller received by e-mail. Every token request carries a DPoP proof and,
/// with a wallet provider, the client attestation; the key proof carries the key attestation. A fresh P-256
/// key per credential; the credential is checked against the issuer's anchors and its key binding before it is
/// stored. Presentation: OpenID4VP 1.0; only claims the request asks for and the traveller approved are disclosed.
/// </summary>
public sealed class WalletClient(HttpClient http, IHolderKeyStore keys, ICredentialStore credentials, ITrustAnchors anchors, TimeProvider time, WalletOptions options, IWalletProvider? walletProvider = null)
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> _dpopNonces = new(StringComparer.Ordinal);

    /// <summary>Reads an offer link (a scanned QR code or an opened link) so the app can ask for a transaction code or start sign-in.</summary>
    public async Task<CredentialOffer> ReadOfferAsync(string offerLink, CancellationToken ct)
    {
        var (offer, offerUri) = CredentialOffer.ParseLink(offerLink);
        offer ??= CredentialOffer.Parse(await GetStringAsync(offerUri!, ct));
        RequireAllowedUri(offer.CredentialIssuer);
        return offer;
    }

    /// <summary>Receives the credential of an offer with a pre-authorised code; <paramref name="txCode"/> is required when the offer says so.</summary>
    public async Task<StoredCredential> ReceiveOfferAsync(string offerLink, string? txCode, CancellationToken ct)
    {
        var offer = await ReadOfferAsync(offerLink, ct);
        if (offer.PreAuthorizedCode is null)
        {
            throw new WalletException("authorization_required", "this offer needs sign-in; use the authorisation code flow");
        }

        if (offer.TxCode is not null && string.IsNullOrWhiteSpace(txCode))
        {
            throw new WalletException("tx_code_required", offer.TxCode.Description ?? "enter the code that was sent to you");
        }

        var issuer = await DiscoverAsync(offer.CredentialIssuer, offer.CredentialConfigurationIds, ct);
        using var prepared = await PrepareKeysAsync(ct);
        using var dpopKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        try
        {
            var form = new Dictionary<string, string>
            {
                ["grant_type"] = CredentialProtocol.PreAuthorizedCodeGrant,
                ["pre-authorized_code"] = offer.PreAuthorizedCode,
            };
            if (offer.TxCode is not null)
            {
                form["tx_code"] = txCode!.Trim();
            }

            var token = await DpopPostAsync(issuer.TokenEndpoint, () => new FormUrlEncodedContent(form), dpopKey, null, prepared, issuer.AuthorizationServer, ct);
            return await IssueCredentialAsync(issuer, prepared, AccessToken(token), dpopKey, ct);
        }
        catch
        {
            await keys.DeleteAsync(prepared.HolderKeyId, CancellationToken.None);
            throw;
        }
        finally
        {
            await DeleteInstanceKeyAsync(prepared);
        }
    }

    /// <summary>
    /// Starts the authorisation code flow at a credential issuer (from an offer's issuer_state, or wallet-initiated):
    /// gets attestations, pushes the authorisation request and returns the URL to open in a browser tab.
    /// </summary>
    public async Task<AuthorizationSession> BeginAuthorizationAsync(string credentialIssuer, string? issuerState, IReadOnlyList<string>? configurationIds, CancellationToken ct)
    {
        RequireAllowedUri(credentialIssuer);
        var issuer = await DiscoverAsync(credentialIssuer, configurationIds, ct);
        if (issuer.ParEndpoint is null || issuer.AuthorizationEndpoint is null)
        {
            throw new WalletException("invalid_issuer_metadata", "the authorisation server has no pushed authorisation request endpoint");
        }

        var prepared = await PrepareKeysAsync(ct);
        var dpopKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        try
        {
            var verifier = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));
            var state = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(16));
            var clientId = prepared.Attestations?.ClientId ?? options.ClientId;
            var form = new Dictionary<string, string>
            {
                ["response_type"] = "code",
                ["client_id"] = clientId,
                ["redirect_uri"] = issuer.RedirectUri,
                ["code_challenge"] = Base64UrlEncoder.Encode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))),
                ["code_challenge_method"] = "S256",
                ["scope"] = issuer.Scope,
                ["state"] = state,
            };
            if (issuerState is not null)
            {
                form["issuer_state"] = issuerState;
            }

            if (options.HomeCountry?.Invoke() is { Length: 2 } homeCountry)
            {
                form["home_country"] = homeCountry;
            }

            var par = await DpopPostAsync(issuer.ParEndpoint, () => new FormUrlEncodedContent(form), dpopKey, null, prepared, issuer.AuthorizationServer, ct);
            var requestUri = par["request_uri"]?.GetValue<string>() ?? throw new WalletException("invalid_par_response", "no request_uri");
            var url = $"{issuer.AuthorizationEndpoint}{(issuer.AuthorizationEndpoint.Contains('?', StringComparison.Ordinal) ? "&" : "?")}client_id={Uri.EscapeDataString(clientId)}&request_uri={Uri.EscapeDataString(requestUri)}";
            return new AuthorizationSession(url, state, verifier, issuer, prepared, dpopKey);
        }
        catch
        {
            await keys.DeleteAsync(prepared.HolderKeyId, CancellationToken.None);
            await DeleteInstanceKeyAsync(prepared);
            prepared.Dispose();
            dpopKey.Dispose();
            throw;
        }
    }

    /// <summary>Finishes the flow with the redirect the browser tab returned (RFC 6749 section 4.1.2, RFC 9207 iss check).</summary>
    public async Task<StoredCredential> CompleteAuthorizationAsync(AuthorizationSession session, string callbackUrl, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(session);
        try
        {
            var query = Query(callbackUrl);
            if (!query.TryGetValue("state", out var state) || state != session.State)
            {
                throw new WalletException("invalid_state", "the sign-in answer does not belong to this request");
            }

            if (query.TryGetValue("iss", out var iss) && iss != session.Issuer.AuthorizationServer)
            {
                throw new WalletException("invalid_issuer", "the sign-in answer comes from another authorisation server");
            }

            if (query.TryGetValue("error", out var error))
            {
                throw new WalletException(error, query.GetValueOrDefault("error_description") ?? "sign-in was not completed");
            }

            var code = query.GetValueOrDefault("code") ?? throw new WalletException("invalid_request", "no code in the sign-in answer");
            var form = new Dictionary<string, string>
            {
                ["grant_type"] = "authorization_code",
                ["code"] = code,
                ["redirect_uri"] = session.RedirectUri,
                ["code_verifier"] = session.CodeVerifier,
                ["client_id"] = session.Keys.Attestations?.ClientId ?? options.ClientId,
            };
            var token = await DpopPostAsync(session.Issuer.TokenEndpoint, () => new FormUrlEncodedContent(form), session.DpopKey, null, session.Keys, session.Issuer.AuthorizationServer, ct);
            return await IssueCredentialAsync(session.Issuer, session.Keys, AccessToken(token), session.DpopKey, ct);
        }
        catch
        {
            await keys.DeleteAsync(session.Keys.HolderKeyId, CancellationToken.None);
            throw;
        }
        finally
        {
            await DeleteInstanceKeyAsync(session.Keys);
        }
    }

    /// <summary>
    /// Reads a verifier's request (a scanned QR code or an opened link) and finds the credentials that can answer it. A
    /// request by reference is fetched and must be signed under the x509_hash prefix by a certificate under a pinned root.
    /// </summary>
    public async Task<PresentationPlan> PreparePresentationAsync(string requestLink, CancellationToken ct)
    {
        PresentationRequest request;
        try
        {
            if (Openid4Vp.ParseRequestReference(requestLink) is { } reference)
            {
                RequireAllowedUri(reference.RequestUri);
                using var get = new HttpRequestMessage(HttpMethod.Get, reference.RequestUri);
                get.Headers.Accept.ParseAdd(Openid4Vp.RequestObjectMediaType);
                using var response = await http.SendAsync(get, ct);
                if (!response.IsSuccessStatusCode)
                {
                    throw new WalletException("invalid_request_uri", "the verifier's request is no longer available");
                }

                request = await Openid4Vp.ReadRequestObjectAsync(await response.Content.ReadAsStringAsync(ct), reference.ClientId, await anchors.VerifierRootsAsync(ct), time.GetUtcNow());
            }
            else
            {
                request = Openid4Vp.ParseAuthorizationRequest(requestLink);
            }
        }
        catch (CredentialException e)
        {
            throw new WalletException(e.Code, e.Message);
        }

        RequireAllowedUri(request.ResponseUri);
        var origin = new Uri(request.ResponseUri).GetLeftPart(UriPartial.Authority);
        var candidates = (await credentials.ListAsync(ct))
            .Where(c => c.Vct == request.Vct && (c.ValidUntil is null || c.ValidUntil > time.GetUtcNow()))
            .OrderByDescending(c => new Uri(c.Issuer).GetLeftPart(UriPartial.Authority) == origin)
            .ThenByDescending(c => c.ReceivedAt)
            .ToList();
        return new PresentationPlan(request, request.VerifierName ?? origin, candidates);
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
        var vpToken = Openid4Vp.VpToken(plan.Request.CredentialQueryId, presentation);
        await RespondAsync(plan, new JsonObject { ["vp_token"] = JsonNode.Parse(vpToken) }, new Dictionary<string, string> { ["vp_token"] = vpToken }, ct);
    }

    /// <summary>Tells the verifier the traveller declined (OpenID4VP error access_denied), so it stops waiting.</summary>
    public Task DeclineAsync(PresentationPlan plan, CancellationToken ct) =>
        RespondAsync(plan, new JsonObject { ["error"] = "access_denied" }, new Dictionary<string, string> { ["error"] = "access_denied" }, ct);

    /// <summary>direct_post.jwt: the response encrypted to the verifier's key in one "response" parameter; direct_post: plain form fields.</summary>
    private Task RespondAsync(PresentationPlan plan, JsonObject encrypted, Dictionary<string, string> plain, CancellationToken ct)
    {
        Dictionary<string, string> form;
        if (plan.Request.ResponseMode == Openid4Vp.ResponseModeDirectPostJwt)
        {
            try
            {
                form = new Dictionary<string, string> { ["response"] = Openid4Vp.EncryptResponse(plan.Request, encrypted) };
            }
            catch (CredentialException e)
            {
                throw new WalletException(e.Code, e.Message);
            }
        }
        else
        {
            form = new Dictionary<string, string>(plain) { ["state"] = plan.Request.State };
        }

        return PostAsync(plan.Request.ResponseUri, new FormUrlEncodedContent(form), null, ct);
    }

    /// <summary>Removes a credential and its holder key.</summary>
    public async Task RemoveAsync(StoredCredential credential, CancellationToken ct)
    {
        await credentials.DeleteAsync(credential.Id, ct);
        await keys.DeleteAsync(credential.KeyId, ct);
    }

    private async Task<IssuerContext> DiscoverAsync(string credentialIssuer, IReadOnlyList<string>? configurationIds, CancellationToken ct)
    {
        var issuerMetadata = await GetJsonAsync(WellKnown(credentialIssuer, "openid-credential-issuer"), ct);
        if (issuerMetadata["credential_issuer"]?.GetValue<string>() != credentialIssuer)
        {
            throw new WalletException("invalid_issuer_metadata", "the metadata names another credential issuer");
        }

        var supported = issuerMetadata["credential_configurations_supported"] as JsonObject ?? [];
        var (configurationId, config) = (configurationIds ?? supported.Select(p => p.Key).ToList())
            .Select(id => (Id: id, Config: supported[id]))
            .FirstOrDefault(c => c.Config?["format"]?.GetValue<string>() == CredentialProtocol.SdJwtVcFormat && c.Config["vct"] is not null);
        if (configurationId is null || config is null)
        {
            throw new WalletException("unsupported_credential_format", "the issuer offers no dc+sd-jwt credential this wallet can hold");
        }

        var authorizationServer = issuerMetadata["authorization_servers"] is JsonArray { Count: > 0 } servers ? servers[0]!.GetValue<string>() : credentialIssuer;
        RequireAllowedUri(authorizationServer);
        var asMetadata = await GetJsonAsync(WellKnown(authorizationServer, "oauth-authorization-server"), ct);
        if (asMetadata["issuer"]?.GetValue<string>() != authorizationServer)
        {
            throw new WalletException("invalid_issuer_metadata", "the authorisation server metadata names another issuer");
        }

        return new IssuerContext(
            credentialIssuer,
            authorizationServer,
            configurationId,
            config["vct"]!.GetValue<string>(),
            config["scope"]?.GetValue<string>() ?? configurationId,
            Endpoint(asMetadata, "token_endpoint"),
            Endpoint(issuerMetadata, "credential_endpoint"),
            Endpoint(issuerMetadata, "nonce_endpoint"),
            asMetadata["pushed_authorization_request_endpoint"] is null ? null : Endpoint(asMetadata, "pushed_authorization_request_endpoint"),
            asMetadata["authorization_endpoint"] is null ? null : Endpoint(asMetadata, "authorization_endpoint"),
            options.RedirectUri);
    }

    /// <summary>
    /// A new holder key, and with a wallet provider: a new instance key for this flow, both created with the
    /// provider's challenge so the keystore's attestation carries it, then the provider's attestations.
    /// </summary>
    private async Task<PreparedKeys> PrepareKeysAsync(CancellationToken ct)
    {
        var holderKeyId = Guid.NewGuid().ToString("N");
        if (walletProvider is null)
        {
            return new PreparedKeys(holderKeyId, await keys.CreateAsync(holderKeyId, null, ct), null, null, null);
        }

        var challenge = await walletProvider.ChallengeAsync(ct);
        var instanceKeyId = "instance-" + Guid.NewGuid().ToString("N");
        var instance = await keys.CreateAsync(instanceKeyId, challenge, ct);
        ECDsa? holder = null;
        try
        {
            holder = await keys.CreateAsync(holderKeyId, challenge, ct);
            var attestations = await walletProvider.AttestAsync(new AttestationRequest(challenge, await EvidenceAsync(instanceKeyId, instance, challenge, ct), [await EvidenceAsync(holderKeyId, holder, challenge, ct)]), ct);
            return new PreparedKeys(holderKeyId, holder, instanceKeyId, instance, attestations);
        }
        catch
        {
            holder?.Dispose();
            instance.Dispose();
            await keys.DeleteAsync(holderKeyId, CancellationToken.None);
            await keys.DeleteAsync(instanceKeyId, CancellationToken.None);
            throw;
        }
    }

    private async Task<KeyEvidence> EvidenceAsync(string keyId, ECDsa key, string challenge, CancellationToken ct) =>
        await keys.AttestationChainAsync(keyId, ct) is { Count: > 0 } chain
            ? new KeyEvidence(chain.Select(Convert.ToBase64String).ToList(), null, null)
            : new KeyEvidence(null, EcJwk.PublicJwk(key), KeyPossessionProof.Create(key, challenge, time.GetUtcNow()));

    private async Task DeleteInstanceKeyAsync(PreparedKeys prepared)
    {
        if (prepared.InstanceKeyId is not null)
        {
            await keys.DeleteAsync(prepared.InstanceKeyId, CancellationToken.None);
        }
    }

    private async Task<StoredCredential> IssueCredentialAsync(IssuerContext issuer, PreparedKeys prepared, string accessToken, ECDsa dpopKey, CancellationToken ct)
    {
        // OpenID4VCI 1.0 section 7: a fresh c_nonce from the nonce endpoint.
        var nonce = (await PostAsync(issuer.NonceEndpoint, null, null, ct))["c_nonce"]?.GetValue<string>()
            ?? throw new WalletException("invalid_nonce_response", "the issuer gave no c_nonce");
        var request = new JsonObject
        {
            ["credential_configuration_id"] = issuer.ConfigurationId,
            ["proofs"] = new JsonObject { ["jwt"] = new JsonArray(Holder.CreateProof(prepared.Holder, issuer.CredentialIssuer, nonce, time.GetUtcNow(), prepared.Attestations?.KeyAttestation)) },
        };
        var response = await DpopPostAsync(issuer.CredentialEndpoint, () => JsonContent.Create(request), dpopKey, accessToken, null, null, ct);
        var sdJwt = response["credentials"] is JsonArray { Count: 1 } issued && issued[0]?["credential"] is JsonValue v && v.TryGetValue<string>(out var c)
            ? c
            : throw new WalletException("invalid_credential_response", "expected exactly one credential");

        VerifiedPresentation claims;
        try
        {
            var verified = await CredentialVerifier.VerifyIssuedAsync(sdJwt, await IssuerKeysAsync(issuer.CredentialIssuer, ct), issuer.CredentialIssuer, issuer.Vct, time.GetUtcNow());
            if (verified.HolderThumbprint != EcJwk.Thumbprint(EcJwk.PublicJwk(prepared.Holder)))
            {
                throw new WalletException("invalid_credential", "the credential is bound to another key");
            }

            claims = verified.Claims;
        }
        catch (CredentialException e)
        {
            throw new WalletException(e.Code, e.Message);
        }

        var stored = new StoredCredential(Guid.NewGuid(), issuer.CredentialIssuer, issuer.Vct, sdJwt, prepared.HolderKeyId, time.GetUtcNow(), claims.ValidUntil, Holder.DisclosableClaims(sdJwt));
        await credentials.SaveAsync(stored, ct);
        return stored;
    }

    /// <summary>
    /// POST with a DPoP proof (RFC 9449) and, for the authorisation server, the client attestation and a fresh PoP.
    /// A use_dpop_nonce answer is retried once with the nonce the server sent; nonces are kept per server.
    /// </summary>
    private async Task<JsonObject> DpopPostAsync(string uri, Func<HttpContent> content, ECDsa dpopKey, string? accessToken, PreparedKeys? client, string? audience, CancellationToken ct)
    {
        RequireAllowedUri(uri);
        var origin = new Uri(uri).GetLeftPart(UriPartial.Authority);
        for (var attempt = 0; ; attempt++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, uri) { Content = content() };
            var now = time.GetUtcNow();
            request.Headers.Add(Dpop.Header, Dpop.CreateProof(dpopKey, "POST", uri, now, accessToken, _dpopNonces.GetValueOrDefault(origin)));
            if (accessToken is not null)
            {
                request.Headers.Authorization = new(Dpop.TokenType, accessToken);
            }

            if (client?.Attestations is { } attestations && client.Instance is not null && audience is not null)
            {
                request.Headers.Add(ClientAttestation.Header, attestations.ClientAttestation);
                request.Headers.Add(ClientAttestation.PopHeader, ClientAttestation.CreatePop(client.Instance, attestations.ClientId, audience, now));
            }

            using var response = await http.SendAsync(request, ct);
            if (response.Headers.TryGetValues(Dpop.NonceHeader, out var nonces) && nonces.FirstOrDefault() is { Length: > 0 } nonce)
            {
                _dpopNonces[origin] = nonce;
            }

            var body = await response.Content.ReadAsStringAsync(ct);
            if (response.IsSuccessStatusCode)
            {
                return body.Length == 0 ? [] : ReadObject(body, uri);
            }

            var error = TryReadObject(body);
            var code = error?["error"]?.GetValue<string>() ?? "server_error";
            if (code == Dpop.UseNonceError && attempt == 0)
            {
                continue;
            }

            throw new WalletException(code, error?["error_description"]?.GetValue<string>() ?? $"POST {uri} returned {(int)response.StatusCode}");
        }
    }

    private static string AccessToken(JsonObject token) =>
        token["token_type"]?.GetValue<string>() is { } type && !type.Equals(Dpop.TokenType, StringComparison.OrdinalIgnoreCase)
            ? throw new WalletException("invalid_token_response", "the access token is not DPoP-bound")
            : token["access_token"]?.GetValue<string>() ?? throw new WalletException("invalid_token_response", "no access_token");

    private static Dictionary<string, string> Query(string url)
    {
        var q = url.IndexOf('?', StringComparison.Ordinal);
        return q < 0 ? [] : url[(q + 1)..].Split('#')[0].Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p.Split('=', 2))
            .GroupBy(p => Uri.UnescapeDataString(p[0]), StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First().Length > 1 ? Uri.UnescapeDataString(g.First()[1].Replace('+', ' ')) : string.Empty, StringComparer.Ordinal);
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
/// Pilot anchors: the home service's published list of credential issuers and their country CAs (GET /wallet/trust-anchors),
/// read once and cached. A production build pins the anchors instead (<see cref="StaticTrustAnchors"/>).
/// </summary>
public sealed class HomeTrustAnchors(HttpClient http, Func<Uri> homeBaseUrl) : ITrustAnchors
{
    private Dictionary<string, IReadOnlyList<System.Security.Cryptography.X509Certificates.X509Certificate2>>? _cache;

    public async Task<IReadOnlyList<System.Security.Cryptography.X509Certificates.X509Certificate2>> CredentialRootsAsync(string credentialIssuer, CancellationToken ct)
    {
        if (_cache is null || !_cache.ContainsKey(credentialIssuer))
        {
            var document = JsonNode.Parse(await http.GetStringAsync(new Uri(homeBaseUrl(), "/wallet/trust-anchors"), ct));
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

    public async Task<IReadOnlyList<System.Security.Cryptography.X509Certificates.X509Certificate2>> VerifierRootsAsync(CancellationToken ct)
    {
        if (_cache is null)
        {
            await CredentialRootsAsync(string.Empty, ct);
        }

        return _cache!.Values.SelectMany(r => r).ToList();
    }
}
