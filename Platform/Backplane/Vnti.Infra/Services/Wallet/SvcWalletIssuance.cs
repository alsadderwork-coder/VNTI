using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Microsoft.IdentityModel.Tokens;
using NHibernate;
using NHibernate.Linq;
using Vnti.Contracts.Credentials;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Messaging;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Security.Tokens;
using Vnti.Infra.Services.Applications;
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

public sealed record WalletTokenResult(string AccessToken, int ExpiresIn);

/// <summary>A new credential offer: the openid-credential-offer URI and its transaction code, which travels by another channel.</summary>
public sealed record WalletOfferIssued(string Uri, string TxCode);

/// <summary>The headers a wallet authenticates with (RFC 9449, attestation-based client authentication).</summary>
public sealed record WalletRequestHeaders(string? Dpop, string? ClientAttestation, string? ClientAttestationPop);

/// <summary>Token request form fields of both grants (RFC 6749 section 4.1.3, OpenID4VCI 1.0 section 6.1).</summary>
public sealed record WalletTokenRequest(string? GrantType, string? PreAuthorizedCode, string? TxCode, string? Code, string? RedirectUri, string? CodeVerifier, string? ClientId);

/// <summary>Pushed authorisation request form fields (RFC 9126 with RFC 7636 and OpenID4VCI 1.0 section 5).</summary>
public sealed record WalletParRequest(string? ResponseType, string? ClientId, string? RedirectUri, string? CodeChallenge, string? CodeChallengeMethod, string? Scope, string? IssuerState, string? State, string? DpopJkt, string? HomeCountry = null);

public sealed record WalletParResult(string RequestUri, int ExpiresIn);

/// <summary>Credential request body of OpenID4VCI 1.0 (section 8.2), jwt proof type only.</summary>
public sealed record WalletCredentialRequest(
    [property: JsonPropertyName("credential_configuration_id")] string? CredentialConfigurationId,
    [property: JsonPropertyName("credential_identifier")] string? CredentialIdentifier,
    [property: JsonPropertyName("proofs")] WalletProofs? Proofs);

public sealed record WalletProofs([property: JsonPropertyName("jwt")] IReadOnlyList<string>? Jwt);

/// <summary>Wallet issuance settings of a node (section "Wallet").</summary>
public sealed class WalletIssuanceOptions
{
    public const string Section = "Wallet";

    /// <summary>Client attestation at PAR and at the token endpoint of the authorisation code grant (HAIP 1.0 section 4.4). Optional for the pre-authorised code grant.</summary>
    public bool RequireClientAttestation { get; set; } = true;

    /// <summary>
    /// Weakest holder key storage accepted (OpenID4VCI 1.0 Appendix D.2 values, or "software"). Above "software" a
    /// key attestation from a pinned wallet provider is required in the key proof.
    /// </summary>
    public string MinimumKeyStorage { get; set; } = KeyAttestation.Moderate;

    /// <summary>
    /// Each member's traveller portal page where its travellers sign in and approve (ADR-027 decision 3, ADR-031),
    /// by country code. The wallet names the traveller's home country in the pushed request (home_country).
    /// </summary>
    public Dictionary<string, string> HomeSignInUrls { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// OpenID4VP requests by value under the redirect_uri prefix with a plain direct_post (ADR-026). Off by default:
    /// requests are signed (x509_hash) and responses encrypted (ADR-027 decision 8); kept one release for older wallets.
    /// </summary>
    public bool AllowUnsignedPresentationRequests { get; set; }

    /// <summary>Wallets allowed to use the authorisation code grant, by client id, with their redirect URIs.</summary>
    public Dictionary<string, WalletClientOptions> Clients { get; set; } = new(StringComparer.Ordinal);
}

public sealed class WalletClientOptions
{
    public List<string> RedirectUris { get; set; } = [];
}

/// <summary>
/// The node as OpenID4VCI 1.0 credential issuer and its own authorisation server (ADR-026, ADR-027). Two grants:
/// the authorisation code flow of HAIP 1.0 (PAR, PKCE S256, client attestation, sign-in at the home service) and the
/// pre-authorised code with a transaction code for an offer shown on another device. Access tokens are DPoP
/// bound with a server nonce; holder keys may need a key attestation. Errors use the protocol's codes.
/// </summary>
public sealed class SvcWalletIssuance(
    UnitOfWork unitOfWork,
    SvcAudit audit,
    SvcCaseStatus caseStatus,
    CredentialSigner signer,
    AssertionReplayGuard replayGuard,
    ICertificateRoots certificateRoots,
    ISourceAttestations attestations,
    WalletIssuanceOptions options,
    NodeSettings node,
    TimeProvider timeProvider)
{
    public const string TokenPath = "/oid4vci/token";
    public const string CredentialPath = "/oid4vci/credential";
    public const string NoncePath = "/oid4vci/nonce";
    public const string ParPath = "/oid4vci/par";
    public const string AuthorizePath = "/oid4vci/authorize";
    public const string HomeCallbackPath = "/oid4vci/home-callback";
    public const string RequestUriPrefix = "urn:ietf:params:oauth:request_uri:";
    public const string AuthorizationCodeGrant = "authorization_code";
    public const int TxCodeLength = 6;
    public const int MaxTxCodeAttempts = 5;

    public static readonly TimeSpan OfferLifetime = TimeSpan.FromDays(30);
    public static readonly TimeSpan AccessTokenLifetime = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan NonceLifetime = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan DpopNonceLifetime = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan RequestUriLifetime = TimeSpan.FromSeconds(90);
    public static readonly TimeSpan AuthorizationLifetime = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan CodeLifetime = TimeSpan.FromSeconds(60);
    public static readonly TimeSpan HomeSignInWindow = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan StatusListLifetime = TimeSpan.FromHours(24);
    public static readonly TimeSpan StatusListTimeToLive = TimeSpan.FromMinutes(5);

    /// <summary>Lists are padded so their size says little about how many authorisations a node issued.</summary>
    public const int MinimumStatusListSize = 1024;

    private string Issuer => signer.CredentialIssuer;

    /// <summary>Assigns the authorisation's status list position once (sequence, never reused).</summary>
    public async Task EnsureStatusIndexAsync(Authorisation authorisation, CancellationToken cancellationToken)
    {
        if (authorisation.StatusListIndex is null)
        {
            authorisation.StatusListIndex = await unitOfWork.Session.CreateSQLQuery("SELECT CAST(nextval('authorisation_status_index_seq') AS integer)").UniqueResultAsync<int>(cancellationToken);
        }
    }

    /// <summary>
    /// Retires the authorisation's status list position (kept INVALID for good) and assigns a new one, so
    /// every wallet copy issued so far fails verification (ADR-028 lost device).
    /// </summary>
    public async Task RetireStatusIndexAsync(Authorisation authorisation, string reason, CancellationToken cancellationToken)
    {
        if (authorisation.StatusListIndex is { } index)
        {
            await unitOfWork.Session.SaveAsync(RetiredStatusIndex.Create(index, authorisation.Id, reason, timeProvider.GetUtcNow()), cancellationToken);
            authorisation.StatusListIndex = null;
        }

        await EnsureStatusIndexAsync(authorisation, cancellationToken);
    }

    /// <summary>
    /// Withdraws earlier offers and creates a new one with both grants: a pre-authorised code that needs the
    /// transaction code (OpenID4VCI 1.0 section 4.1.1) and an issuer_state for the authorisation code flow.
    /// </summary>
    public async Task<WalletOfferIssued> CreateOfferAsync(Authorisation authorisation, CancellationToken cancellationToken)
    {
        await EnsureStatusIndexAsync(authorisation, cancellationToken);
        await WithdrawOffersAsync(authorisation.Id, cancellationToken);
        var now = timeProvider.GetUtcNow();
        var code = Token();
        var issuerState = Token();
        var txCode = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6", CultureInfo.InvariantCulture);
        var expires = now + OfferLifetime < authorisation.ValidUntil ? now + OfferLifetime : authorisation.ValidUntil;
        var offer = WalletOffer.Create(Guid.CreateVersion7(), authorisation.Id, Hash(code), now, expires);
        offer.TxCodeHash = Hash(code + "|" + txCode);
        offer.IssuerStateHash = Hash(issuerState);
        await unitOfWork.Session.SaveAsync(offer, cancellationToken);

        var json = new JsonObject
        {
            ["credential_issuer"] = Issuer,
            ["credential_configuration_ids"] = new JsonArray(CredentialSigner.CredentialConfigurationId),
            ["grants"] = new JsonObject
            {
                [AuthorizationCodeGrant] = new JsonObject { ["issuer_state"] = issuerState },
                [CredentialProtocol.PreAuthorizedCodeGrant] = new JsonObject
                {
                    ["pre-authorized_code"] = code,
                    ["tx_code"] = new JsonObject
                    {
                        ["input_mode"] = "numeric",
                        ["length"] = TxCodeLength,
                        ["description"] = "Enter the code VNTI sent to your email address",
                    },
                },
            },
        };
        return new WalletOfferIssued(CredentialProtocol.CredentialOfferScheme + "?credential_offer=" + Uri.EscapeDataString(json.ToJsonString()), txCode);
    }

    public async Task WithdrawOffersAsync(Guid authorisationId, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var open = await unitOfWork.Session.Query<WalletOffer>().Where(o => o.AuthorisationId == authorisationId && o.WithdrawnAt == null && o.CredentialIssuedAt == null).ToListAsync(cancellationToken);
        foreach (var offer in open)
        {
            offer.WithdrawnAt = now;
        }
    }

    /// <summary>
    /// A stateless DPoP nonce (RFC 9449 section 8): issue time and a keyed MAC over it, valid for a few minutes
    /// on every replica. Proof replay is stopped by the jti store, so the nonce only bounds proof age.
    /// </summary>
    public string DpopNonce()
    {
        var seconds = timeProvider.GetUtcNow().ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        return seconds + "." + NonceMac(seconds);
    }

    /// <summary>Pushed authorisation request (RFC 9126): the wallet authenticates with its client attestation; the request is kept and named by a request_uri.</summary>
    public async Task<WalletParResult> PushAuthorizationRequestAsync(WalletParRequest request, WalletRequestHeaders headers, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var client = await ClientAsync(headers, request.ClientId, options.RequireClientAttestation, cancellationToken);
        var clientId = client?.ClientId ?? request.ClientId;
        if (string.IsNullOrEmpty(clientId) || !options.Clients.TryGetValue(clientId, out var registered))
        {
            throw new CredentialException("invalid_client", "unknown client");
        }

        if (request.ResponseType != "code")
        {
            throw new CredentialException("unsupported_response_type", "only response_type code is supported");
        }

        if (string.IsNullOrEmpty(request.RedirectUri) || !registered.RedirectUris.Contains(request.RedirectUri, StringComparer.Ordinal))
        {
            throw new CredentialException("invalid_request", "redirect_uri is not registered for this client");
        }

        if (request.CodeChallengeMethod != "S256" || request.CodeChallenge is not { Length: 43 })
        {
            throw new CredentialException("invalid_request", "PKCE with S256 is required");
        }

        if (request.Scope is null || !request.Scope.Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains(CredentialSigner.CredentialConfigurationId, StringComparer.Ordinal))
        {
            throw new CredentialException("invalid_scope", $"scope must include {CredentialSigner.CredentialConfigurationId}");
        }

        if (request.State is { Length: > 512 })
        {
            throw new CredentialException("invalid_request", "state is too long");
        }

        Guid? offerId = null;
        if (!string.IsNullOrEmpty(request.IssuerState))
        {
            var stateHash = Hash(request.IssuerState);
            var offer = await unitOfWork.Session.Query<WalletOffer>().SingleOrDefaultAsync(o => o.IssuerStateHash == stateHash, cancellationToken);
            if (offer is null || offer.WithdrawnAt is not null || offer.RedeemedAt is not null || offer.ExpiresAt <= now)
            {
                throw new CredentialException("invalid_request", "issuer_state is not valid");
            }

            offerId = offer.Id;
        }

        var dpopThumbprint = request.DpopJkt;
        if (!string.IsNullOrEmpty(headers.Dpop))
        {
            var proof = await DpopAsync(headers.Dpop, "POST", ParPath, null, null, cancellationToken);
            if (dpopThumbprint is not null && dpopThumbprint != proof.Thumbprint)
            {
                throw new CredentialException(Dpop.InvalidProofError, "dpop_jkt does not match the DPoP proof");
            }

            dpopThumbprint = proof.Thumbprint;
        }

        var home = (request.HomeCountry ?? (options.HomeSignInUrls.Count == 1 ? options.HomeSignInUrls.Keys.First() : string.Empty)).Trim().ToUpperInvariant();
        if (!options.HomeSignInUrls.ContainsKey(home))
        {
            throw new CredentialException("invalid_request", "home_country must name a member's traveller service");
        }

        var requestUri = RequestUriPrefix + Token();
        var authorization = WalletAuthorization.Create(Guid.CreateVersion7(), Hash(requestUri), clientId, request.RedirectUri, request.CodeChallenge, request.State, offerId, dpopThumbprint, client?.KeyStorage, now, now + AuthorizationLifetime);
        authorization.HomeCountry = home;
        await unitOfWork.Session.SaveAsync(authorization, cancellationToken);
        return new WalletParResult(requestUri, (int)RequestUriLifetime.TotalSeconds);
    }

    /// <summary>
    /// Authorisation endpoint: takes the pushed request once and sends the browser to the home service, where the traveller
    /// signs in and approves. Returns the home service URL.
    /// </summary>
    public async Task<string> AuthorizeAsync(string? clientId, string? requestUri, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var requestHash = string.IsNullOrEmpty(requestUri) ? null : Hash(requestUri);
        var authorization = requestHash is null ? null : await unitOfWork.Session.Query<WalletAuthorization>().SingleOrDefaultAsync(a => a.RequestUriHash == requestHash, cancellationToken);
        if (authorization is not null)
        {
            await unitOfWork.Session.LockAsync(authorization, LockMode.Upgrade, cancellationToken);
        }

        if (authorization is null || authorization.ClientId != clientId || authorization.HomeStateHash is not null || authorization.CreatedAt + RequestUriLifetime <= now)
        {
            throw new CredentialException("invalid_request_uri", "the request_uri is unknown, used or expired");
        }

        if (authorization.HomeCountry is null || !options.HomeSignInUrls.TryGetValue(authorization.HomeCountry, out var signInUrl))
        {
            throw new CredentialException("server_error", "the traveller's home sign-in page is not configured");
        }

        var homeState = Token();
        authorization.HomeStateHash = Hash(homeState);
        var query = $"node={Uri.EscapeDataString(node.CountryValue)}&request={authorization.Id:N}&state={Uri.EscapeDataString(homeState)}";
        return signInUrl + (signInUrl.Contains('?', StringComparison.Ordinal) ? "&" : "?") + query;
    }

    /// <summary>
    /// The home service sends the browser back with its signed statement (the home service federation key, for this node, about this
    /// request). The node checks the traveller is the subject of the authorisation and redirects to the wallet with
    /// a single-use code. Returns the redirect, which carries an OAuth error when the request cannot continue.
    /// </summary>
    public async Task<string> CompleteHomeSignInAsync(string? requestId, string? assertion, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var session = unitOfWork.Session;
        if (!Guid.TryParseExact(requestId, "N", out var id) || string.IsNullOrEmpty(assertion))
        {
            throw new CredentialException("invalid_request", "request and assertion are required");
        }

        var authorization = await session.GetAsync<WalletAuthorization>(id, LockMode.Upgrade, cancellationToken);
        if (authorization is null || authorization.HomeStateHash is null || authorization.CodeHash is not null || authorization.ExpiresAt <= now)
        {
            throw new CredentialException("invalid_request", "the authorisation request is unknown, finished or expired");
        }

        var check = await attestations.VerifyAsync(assertion, Deployments.Home(authorization.HomeCountry ?? string.Empty), id);
        var signIn = check.IsValid ? check.Body!.Value.Deserialize<WalletSignInV1>() : null;
        if (signIn is null || !FixedEquals(Hash(signIn.State), authorization.HomeStateHash) || (now - signIn.IssuedAt).Duration() > HomeSignInWindow)
        {
            await audit.AppendAsync(session, new AuditEntry("wallet", "wallet.sign-in-refused", AuditOutcomes.Denied, TargetType: nameof(WalletAuthorization), TargetId: id.ToString(), Reason: check.Problem ?? "state or time does not match"), cancellationToken);
            authorization.HomeStateHash = null;
            return Redirect(authorization, ("error", "access_denied"));
        }

        var authorisation = await ResolveAuthorisationAsync(authorization, signIn, cancellationToken);
        if (authorisation is null)
        {
            await audit.AppendAsync(session, new AuditEntry("wallet", "wallet.sign-in-refused", AuditOutcomes.Denied, TargetType: nameof(WalletAuthorization), TargetId: id.ToString(), Reason: "no active authorisation of this subject"), cancellationToken);
            authorization.HomeStateHash = null;
            return Redirect(authorization, ("error", "access_denied"));
        }

        var code = Token();
        authorization.SubjectId = signIn.SubjectId;
        authorization.AuthorisationId = authorisation.Id;
        authorization.CodeHash = Hash(code);
        authorization.CodeExpiresAt = now + CodeLifetime;
        await audit.AppendAsync(session, new AuditEntry("wallet", "wallet.authorised", AuditOutcomes.Succeeded, TargetType: nameof(Authorisation), TargetId: authorisation.Id.ToString(), Reason: $"client {authorization.ClientId}"), cancellationToken);
        return Redirect(authorization, ("code", code));
    }

    /// <summary>Token endpoint (OpenID4VCI 1.0 section 6): either grant, always a DPoP proof with the server nonce.</summary>
    public async Task<WalletTokenResult> TokenAsync(WalletTokenRequest request, WalletRequestHeaders headers, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var session = unitOfWork.Session;
        WalletAccessToken token;
        var accessToken = Token();
        if (request.GrantType == CredentialProtocol.PreAuthorizedCodeGrant)
        {
            var client = await ClientAsync(headers, request.ClientId, required: false, cancellationToken);
            var proof = await DpopAsync(headers.Dpop, "POST", TokenPath, null, null, cancellationToken);
            var codeHash = string.IsNullOrEmpty(request.PreAuthorizedCode) ? null : Hash(request.PreAuthorizedCode);
            var offer = codeHash is null ? null : await session.Query<WalletOffer>().SingleOrDefaultAsync(o => o.CodeHash == codeHash, cancellationToken);
            if (offer is not null)
            {
                await session.LockAsync(offer, LockMode.Upgrade, cancellationToken);
            }

            if (offer is null || offer.RedeemedAt is not null || offer.WithdrawnAt is not null || offer.ExpiresAt <= now)
            {
                await audit.AppendAsync(session, new AuditEntry("wallet", "wallet.token-refused", AuditOutcomes.Denied, TargetType: nameof(WalletOffer), TargetId: offer?.Id.ToString(), Reason: "unknown, used, withdrawn or expired offer"), cancellationToken);
                throw new CredentialException("invalid_grant", "the pre-authorised code is not valid");
            }

            if (offer.TxCodeHash is not null && (string.IsNullOrEmpty(request.TxCode) || !FixedEquals(Hash(request.PreAuthorizedCode + "|" + request.TxCode), offer.TxCodeHash)))
            {
                offer.TxCodeAttempts++;
                if (offer.TxCodeAttempts >= MaxTxCodeAttempts)
                {
                    offer.WithdrawnAt = now;
                }

                await audit.AppendAsync(session, new AuditEntry("wallet", "wallet.tx-code-refused", AuditOutcomes.Denied, TargetType: nameof(WalletOffer), TargetId: offer.Id.ToString(), Reason: $"attempt {offer.TxCodeAttempts}{(offer.WithdrawnAt is null ? string.Empty : ", offer withdrawn")}"), cancellationToken);
                throw new CredentialException("invalid_grant", "the transaction code is not valid");
            }

            offer.RedeemedAt = now;
            token = WalletAccessToken.Create(Guid.CreateVersion7(), Hash(accessToken), offer.AuthorisationId, offer.Id, client?.ClientId, proof.Thumbprint, now + AccessTokenLifetime);
            await audit.AppendAsync(session, new AuditEntry("wallet", "wallet.offer-redeemed", AuditOutcomes.Succeeded, TargetType: nameof(Authorisation), TargetId: offer.AuthorisationId.ToString()), cancellationToken);
        }
        else if (request.GrantType == AuthorizationCodeGrant)
        {
            var client = await ClientAsync(headers, request.ClientId, options.RequireClientAttestation, cancellationToken);
            var proof = await DpopAsync(headers.Dpop, "POST", TokenPath, null, null, cancellationToken);
            var codeHash = string.IsNullOrEmpty(request.Code) ? null : Hash(request.Code);
            var authorization = codeHash is null ? null : await session.Query<WalletAuthorization>().SingleOrDefaultAsync(a => a.CodeHash == codeHash, cancellationToken);
            if (authorization is not null)
            {
                await session.LockAsync(authorization, LockMode.Upgrade, cancellationToken);
            }

            var clientId = client?.ClientId ?? request.ClientId;
            if (authorization is null || authorization.RedeemedAt is not null || authorization.CodeExpiresAt <= now || authorization.AuthorisationId is null
                || authorization.ClientId != clientId || authorization.RedirectUri != request.RedirectUri
                || !PkceMatches(request.CodeVerifier, authorization.CodeChallenge)
                || (authorization.DpopThumbprint is not null && authorization.DpopThumbprint != proof.Thumbprint))
            {
                await audit.AppendAsync(session, new AuditEntry("wallet", "wallet.token-refused", AuditOutcomes.Denied, TargetType: nameof(WalletAuthorization), TargetId: authorization?.Id.ToString(), Reason: "unknown, used or expired code, or client, redirect, PKCE or DPoP key mismatch"), cancellationToken);
                throw new CredentialException("invalid_grant", "the authorisation code is not valid");
            }

            authorization.RedeemedAt = now;
            if (authorization.OfferId is { } offerId && await session.GetAsync<WalletOffer>(offerId, LockMode.Upgrade, cancellationToken) is { RedeemedAt: null } offer)
            {
                offer.RedeemedAt = now;
            }

            token = WalletAccessToken.Create(Guid.CreateVersion7(), Hash(accessToken), authorization.AuthorisationId.Value, authorization.OfferId, clientId, proof.Thumbprint, now + AccessTokenLifetime);
            await audit.AppendAsync(session, new AuditEntry("wallet", "wallet.code-redeemed", AuditOutcomes.Succeeded, TargetType: nameof(Authorisation), TargetId: authorization.AuthorisationId.ToString(), Reason: $"client {clientId}"), cancellationToken);
        }
        else
        {
            throw new CredentialException("unsupported_grant_type", "only the authorisation code and pre-authorised code grants are supported");
        }

        await session.SaveAsync(token, cancellationToken);
        return new WalletTokenResult(accessToken, (int)AccessTokenLifetime.TotalSeconds);
    }

    /// <summary>Nonce endpoint (OpenID4VCI 1.0 section 7): a fresh single-use c_nonce.</summary>
    public async Task<string> NonceAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var session = unitOfWork.Session;
        await session.CreateSQLQuery("DELETE FROM wallet_nonce WHERE expires_at < :cutoff").SetParameter("cutoff", now.AddHours(-1)).ExecuteUpdateAsync(cancellationToken);
        var nonce = Token();
        await session.SaveAsync(WalletNonce.Create(Guid.CreateVersion7(), Hash(nonce), now + NonceLifetime), cancellationToken);
        return nonce;
    }

    /// <summary>
    /// Credential endpoint (OpenID4VCI 1.0 section 8): checks the DPoP-bound access token, the key proof, its nonce,
    /// the key attestation the deployment requires, and that the authorisation is still active, then issues an
    /// SD-JWT VC bound to the proof's key. A fresh offer goes to the traveller for another device.
    /// </summary>
    public async Task<string> IssueAsync(string? accessToken, WalletRequestHeaders headers, WalletCredentialRequest request, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var session = unitOfWork.Session;
        var tokenHash = string.IsNullOrEmpty(accessToken) ? null : Hash(accessToken);
        var token = tokenHash is null ? null : await session.Query<WalletAccessToken>().SingleOrDefaultAsync(t => t.TokenHash == tokenHash, cancellationToken);
        if (token is not null)
        {
            await session.LockAsync(token, LockMode.Upgrade, cancellationToken);
        }

        if (token is null || token.ExpiresAt <= now || token.CredentialIssuedAt is not null)
        {
            throw new CredentialException("invalid_token", "the access token is not valid");
        }

        await DpopAsync(headers.Dpop, "POST", CredentialPath, accessToken, token.DpopThumbprint, cancellationToken);
        if (request.CredentialIdentifier is not null || request.CredentialConfigurationId != CredentialSigner.CredentialConfigurationId)
        {
            throw new CredentialException("unknown_credential_configuration", "unknown credential configuration");
        }

        if (request.Proofs?.Jwt is not { Count: 1 } proofs)
        {
            throw new CredentialException("invalid_credential_request", "exactly one jwt key proof is required");
        }

        var proof = await CredentialVerifier.VerifyProofAsync(proofs[0], Issuer, now);
        var nonceHash = Hash(proof.Nonce);
        var nonce = await session.Query<WalletNonce>().SingleOrDefaultAsync(n => n.NonceHash == nonceHash, cancellationToken);
        if (nonce is null || nonce.UsedAt is not null || nonce.ExpiresAt <= now)
        {
            throw new CredentialException("invalid_nonce", "the c_nonce is unknown, used or expired");
        }

        nonce.UsedAt = now;
        var keyStorage = await KeyStorageAsync(proof, now);
        var authorisation = await session.GetAsync<Authorisation>(token.AuthorisationId, LockMode.Upgrade, cancellationToken);
        if (authorisation is null || authorisation.Status != AuthorisationStatus.Active || authorisation.ValidUntil <= now)
        {
            await audit.AppendAsync(session, new AuditEntry("wallet", "authorisation.wallet-issue-refused", AuditOutcomes.Denied, TargetType: nameof(Authorisation), TargetId: token.AuthorisationId.ToString(), Reason: $"status {authorisation?.Status}"), cancellationToken);
            throw new CredentialException("credential_request_denied", "the authorisation is not active");
        }

        var application = await session.GetAsync<DestinationApplication>(authorisation.ApplicationId, cancellationToken);
        var package = caseStatus.ReadPackage(application);
        var documentNumber = authorisation.DocumentNumberProtected is { } protectedNumber ? caseStatus.Protector.Unprotect(protectedNumber) : package.Document.Number;
        await EnsureStatusIndexAsync(authorisation, cancellationToken);
        var credential = signer.SignSdJwtVc(authorisation, documentNumber, package.Applicant.GivenNames, package.Applicant.Surname, proof.HolderJwk, now);

        token.CredentialIssuedAt = now;
        token.HolderKeyThumbprint = proof.Thumbprint;
        token.HolderKeyStorage = keyStorage;
        if (token.OfferId is { } offerId && await session.GetAsync<WalletOffer>(offerId, cancellationToken) is { } offer)
        {
            offer.CredentialIssuedAt = now;
        }

        await audit.AppendAsync(session, new AuditEntry("wallet", "authorisation.wallet-issued", AuditOutcomes.Succeeded, TargetType: nameof(Authorisation), TargetId: authorisation.Id.ToString(), Reason: $"holder key {proof.Thumbprint}, storage {keyStorage ?? "unattested"}, client {token.ClientId ?? "anonymous"}", CorrelationId: application.HomeDraftId.ToString()), cancellationToken);
        var fresh = await CreateOfferAsync(authorisation, cancellationToken);
        await caseStatus.NotifyHomeAsync(application, new StatusExtras(
            NextAction: "Your authorisation was added to a wallet",
            CredentialJws: authorisation.CredentialJws,
            ValidUntil: authorisation.ValidUntil,
            TravellerStatus: DraftStatus.Granted,
            WalletOffer: fresh.Uri,
            WalletTxCode: fresh.TxCode), cancellationToken);
        return credential;
    }

    /// <summary>The node's Token Status List: Active is VALID, Suspended is SUSPENDED, every other state is INVALID.</summary>
    public async Task<string> StatusListAsync(CancellationToken cancellationToken)
    {
        var rows = await unitOfWork.Session.Query<Authorisation>()
            .Where(a => a.StatusListIndex != null)
            .Select(a => new { Index = a.StatusListIndex!.Value, a.Status })
            .ToListAsync(cancellationToken);
        var retired = await unitOfWork.Session.Query<RetiredStatusIndex>().Select(r => r.Id).ToListAsync(cancellationToken);
        var highest = rows.Select(r => r.Index).Concat(retired).DefaultIfEmpty(-1).Max();
        var size = Math.Max(MinimumStatusListSize, highest + 1);
        var statuses = new byte[size];
        foreach (var index in retired)
        {
            statuses[index] = (byte)TokenStatus.Invalid;
        }

        foreach (var row in rows)
        {
            statuses[row.Index] = (byte)(row.Status switch
            {
                AuthorisationStatus.Active => TokenStatus.Valid,
                AuthorisationStatus.Suspended => TokenStatus.Suspended,
                _ => TokenStatus.Invalid,
            });
        }

        return signer.SignStatusList(statuses, timeProvider.GetUtcNow(), StatusListLifetime, StatusListTimeToLive);
    }

    /// <summary>Issuer metadata (OpenID4VCI 1.0 section 12.2). The node is its own authorisation server.</summary>
    public JsonObject IssuerMetadata()
    {
        var proofType = new JsonObject { ["proof_signing_alg_values_supported"] = new JsonArray("ES256") };
        if (KeyAttestation.Rank(options.MinimumKeyStorage) > 0)
        {
            proofType["key_attestations_required"] = new JsonObject { ["key_storage"] = new JsonArray(AcceptedKeyStorage().Select(v => (JsonNode)v).ToArray()) };
        }

        return new JsonObject
        {
            ["credential_issuer"] = Issuer,
            ["credential_endpoint"] = Issuer + CredentialPath,
            ["nonce_endpoint"] = Issuer + NoncePath,
            ["batch_credential_issuance"] = new JsonObject { ["batch_size"] = 1 },
            ["display"] = new JsonArray(new JsonObject { ["name"] = "VNTI destination authorisation", ["locale"] = "en" }, new JsonObject { ["name"] = "تصريح الوجهة VNTI", ["locale"] = "ar" }),
            ["credential_configurations_supported"] = new JsonObject
            {
                [CredentialSigner.CredentialConfigurationId] = new JsonObject
                {
                    ["format"] = CredentialProtocol.SdJwtVcFormat,
                    ["vct"] = CredentialProtocol.AuthorisationVct,
                    ["scope"] = CredentialSigner.CredentialConfigurationId,
                    ["cryptographic_binding_methods_supported"] = new JsonArray("jwk"),
                    ["credential_signing_alg_values_supported"] = new JsonArray("ES256"),
                    ["proof_types_supported"] = new JsonObject { ["jwt"] = proofType },
                },
            },
        };
    }

    /// <summary>OAuth authorisation server metadata (RFC 8414) with PAR, PKCE, DPoP and attestation-based client authentication.</summary>
    public JsonObject AuthorizationServerMetadata() => new()
    {
        ["issuer"] = Issuer,
        ["authorization_endpoint"] = Issuer + AuthorizePath,
        ["token_endpoint"] = Issuer + TokenPath,
        ["pushed_authorization_request_endpoint"] = Issuer + ParPath,
        ["require_pushed_authorization_requests"] = true,
        ["response_types_supported"] = new JsonArray("code"),
        ["grant_types_supported"] = new JsonArray(AuthorizationCodeGrant, CredentialProtocol.PreAuthorizedCodeGrant),
        ["code_challenge_methods_supported"] = new JsonArray("S256"),
        ["dpop_signing_alg_values_supported"] = new JsonArray("ES256"),
        ["token_endpoint_auth_methods_supported"] = new JsonArray("attest_jwt_client_auth"),
        ["client_attestation_signing_alg_values_supported"] = new JsonArray("ES256"),
        ["client_attestation_pop_signing_alg_values_supported"] = new JsonArray("ES256"),
        ["authorization_response_iss_parameter_supported"] = true,
        ["scopes_supported"] = new JsonArray(CredentialSigner.CredentialConfigurationId),
        ["pre-authorized_grant_anonymous_access_supported"] = true,
    };

    /// <summary>SD-JWT VC issuer metadata (draft-ietf-oauth-sd-jwt-vc section 4): where verifiers find the issuer keys.</summary>
    public JsonObject JwtVcIssuerMetadata() => new()
    {
        ["issuer"] = Issuer,
        ["jwks_uri"] = Issuer + "/.well-known/credential-jwks.json",
    };

    private async Task<Authorisation?> ResolveAuthorisationAsync(WalletAuthorization authorization, WalletSignInV1 signIn, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var now = timeProvider.GetUtcNow();
        Authorisation? authorisation = null;
        if (authorization.OfferId is { } offerId)
        {
            var offer = await session.GetAsync<WalletOffer>(offerId, cancellationToken);
            authorisation = offer is null || offer.WithdrawnAt is not null ? null : await session.GetAsync<Authorisation>(offer.AuthorisationId, cancellationToken);
        }
        else if (signIn.DraftId is { } draftId)
        {
            var home = Deployments.Home(authorization.HomeCountry ?? string.Empty);
            var applicationId = await session.Query<DestinationApplication>().Where(a => a.HomeDraftId == draftId && a.HomeDeployment == home).Select(a => (Guid?)a.Id).SingleOrDefaultAsync(cancellationToken);
            authorisation = applicationId is null ? null : await session.Query<Authorisation>().Where(a => a.ApplicationId == applicationId && a.Status == AuthorisationStatus.Active).OrderByDescending(a => a.ValidUntil).FirstOrDefaultAsync(cancellationToken);
        }

        if (authorisation is null || authorisation.Status != AuthorisationStatus.Active || authorisation.ValidUntil <= now)
        {
            return null;
        }

        var application = await session.GetAsync<DestinationApplication>(authorisation.ApplicationId, cancellationToken);
        return application is not null
            && application.HomeDeployment == Deployments.Home(authorization.HomeCountry ?? string.Empty)
            && FixedEquals(application.SubjectId, signIn.SubjectId) ? authorisation : null;
    }

    /// <summary>The holder key's storage from a key attestation in the proof (OpenID4VCI 1.0 Appendix D.1), checked against the deployment's minimum.</summary>
    private async Task<string?> KeyStorageAsync(VerifiedProof proof, DateTimeOffset now)
    {
        var minimum = KeyAttestation.Rank(options.MinimumKeyStorage);
        if (proof.KeyAttestation is null)
        {
            return minimum > 0 ? throw new CredentialException("invalid_proof", "a key attestation is required") : null;
        }

        var attested = await KeyAttestation.VerifyAsync(proof.KeyAttestation, certificateRoots.For(CertificatePurposeNames.WalletProvider), now);
        if (!attested.AttestedKeyThumbprints.Contains(proof.Thumbprint, StringComparer.Ordinal))
        {
            throw new CredentialException("invalid_proof", "the proof key is not one of the attested keys");
        }

        var storage = attested.KeyStorage.OrderByDescending(KeyAttestation.Rank).FirstOrDefault();
        if (KeyAttestation.Rank(storage) < minimum)
        {
            throw new CredentialException("invalid_proof", $"the key storage does not meet {options.MinimumKeyStorage}");
        }

        return storage;
    }

    private IEnumerable<string> AcceptedKeyStorage() =>
        new[] { KeyAttestation.High, KeyAttestation.Moderate, KeyAttestation.EnhancedBasic, KeyAttestation.Basic }.Where(v => KeyAttestation.Rank(v) >= KeyAttestation.Rank(options.MinimumKeyStorage));

    private async Task<VerifiedClientAttestation?> ClientAsync(WalletRequestHeaders headers, string? clientId, bool required, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(headers.ClientAttestation) && string.IsNullOrEmpty(headers.ClientAttestationPop))
        {
            return required ? throw new CredentialException("invalid_client", "client attestation is required") : null;
        }

        var now = timeProvider.GetUtcNow();
        VerifiedClientAttestation client;
        try
        {
            client = await ClientAttestation.VerifyAsync(headers.ClientAttestation, headers.ClientAttestationPop, Issuer, certificateRoots.For(CertificatePurposeNames.WalletProvider), now);
        }
        catch (CredentialException e)
        {
            throw new CredentialException("invalid_client", e.Message);
        }

        if (!string.IsNullOrEmpty(clientId) && clientId != client.ClientId)
        {
            throw new CredentialException("invalid_client", "client_id does not match the client attestation");
        }

        if (!await replayGuard.TryUseAsync($"client-attestation-pop:{client.ClientId}:{client.PopJti}", now + (ClientAttestation.PopWindow * 2), cancellationToken))
        {
            throw new CredentialException("invalid_client", "the client attestation PoP was already used");
        }

        return client;
    }

    private async Task<VerifiedDpopProof> DpopAsync(string? proofJwt, string method, string path, string? accessToken, string? boundThumbprint, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var proof = await Dpop.VerifyAsync(proofJwt, method, Issuer + path, now, accessToken, boundThumbprint);
        if (!NonceIsCurrent(proof.Nonce, now))
        {
            throw new CredentialException(Dpop.UseNonceError, "a DPoP nonce from this server is required");
        }

        if (!await replayGuard.TryUseAsync($"dpop:{proof.Thumbprint}:{proof.Jti}", now + (Dpop.IatWindow * 2), cancellationToken))
        {
            throw new CredentialException(Dpop.InvalidProofError, "the DPoP proof was already used");
        }

        return proof;
    }

    private bool NonceIsCurrent(string? nonce, DateTimeOffset now)
    {
        var dot = nonce?.IndexOf('.', StringComparison.Ordinal) ?? -1;
        if (dot <= 0 || !long.TryParse(nonce.AsSpan(0, dot), NumberStyles.None, CultureInfo.InvariantCulture, out var seconds))
        {
            return false;
        }

        var age = now - DateTimeOffset.FromUnixTimeSeconds(seconds);
        return age >= TimeSpan.FromSeconds(-30) && age <= DpopNonceLifetime && FixedEquals(nonce![(dot + 1)..], NonceMac(nonce[..dot]));
    }

    private string NonceMac(string seconds) => caseStatus.Protector.Lookup("DPOPNONCE" + seconds)[..32];

    private string Redirect(WalletAuthorization authorization, (string Name, string Value) result)
    {
        var query = $"{result.Name}={Uri.EscapeDataString(result.Value)}&iss={Uri.EscapeDataString(Issuer)}";
        if (authorization.State is not null)
        {
            query += "&state=" + Uri.EscapeDataString(authorization.State);
        }

        return authorization.RedirectUri + (authorization.RedirectUri.Contains('?', StringComparison.Ordinal) ? "&" : "?") + query;
    }

    private static bool PkceMatches(string? verifier, string challenge) =>
        verifier is { Length: >= 43 and <= 128 } && FixedEquals(Base64UrlEncoder.Encode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))), challenge);

    private static bool FixedEquals(string a, string b) => CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(a), Encoding.UTF8.GetBytes(b));

    private static string Token() => Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));

    private static string Hash(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
