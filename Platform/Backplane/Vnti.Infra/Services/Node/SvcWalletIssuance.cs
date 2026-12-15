using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using NHibernate;
using NHibernate.Linq;
using Vnti.Core.Domain.Applications;
using Vnti.Core.Domain.Audit;
using Vnti.Core.Domain.Authorisations;
using Vnti.Core.Domain.Travellers;
using Vnti.Credentials;
using Vnti.Infra.Audit;
using Vnti.Infra.Persistence;

namespace Vnti.Infra.Services.Node;

public sealed record WalletTokenResult(string AccessToken, int ExpiresIn);

/// <summary>Credential request body of OpenID4VCI 1.0 (section 8.2), jwt proof type only.</summary>
public sealed record WalletCredentialRequest(
    [property: JsonPropertyName("credential_configuration_id")] string? CredentialConfigurationId,
    [property: JsonPropertyName("credential_identifier")] string? CredentialIdentifier,
    [property: JsonPropertyName("proofs")] WalletProofs? Proofs);

public sealed record WalletProofs([property: JsonPropertyName("jwt")] IReadOnlyList<string>? Jwt);

/// <summary>
/// The node as OpenID4VCI 1.0 credential issuer and its own authorisation server for the pre-authorised
/// code flow (ADR-026). The destination issues directly to the wallet; the Hub only carries the offer to
/// the signed-in traveller (ADR-009, v1.3). Errors use the protocol's error codes.
/// </summary>
public sealed class SvcWalletIssuance(UnitOfWork unitOfWork, SvcAudit audit, SvcCaseStatus caseStatus, CredentialSigner signer, TimeProvider timeProvider)
{
    public static readonly TimeSpan OfferLifetime = TimeSpan.FromDays(30);
    public static readonly TimeSpan AccessTokenLifetime = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan NonceLifetime = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan StatusListLifetime = TimeSpan.FromHours(24);
    public static readonly TimeSpan StatusListTimeToLive = TimeSpan.FromMinutes(5);

    /// <summary>Lists are padded so their size says little about how many authorisations a node issued.</summary>
    public const int MinimumStatusListSize = 1024;

    /// <summary>Assigns the authorisation's status list position once (sequence, never reused).</summary>
    public async Task EnsureStatusIndexAsync(Authorisation authorisation, CancellationToken cancellationToken)
    {
        if (authorisation.StatusListIndex is null)
        {
            authorisation.StatusListIndex = await unitOfWork.Session.CreateSQLQuery("SELECT CAST(nextval('authorisation_status_index_seq') AS integer)").UniqueResultAsync<int>(cancellationToken);
        }
    }

    /// <summary>Withdraws earlier offers and creates a new one; returns the openid-credential-offer URI for the traveller.</summary>
    public async Task<string> CreateOfferAsync(Authorisation authorisation, CancellationToken cancellationToken)
    {
        await EnsureStatusIndexAsync(authorisation, cancellationToken);
        await WithdrawOffersAsync(authorisation.Id, cancellationToken);
        var now = timeProvider.GetUtcNow();
        var code = Token();
        var expires = now + OfferLifetime < authorisation.ValidUntil ? now + OfferLifetime : authorisation.ValidUntil;
        await unitOfWork.Session.SaveAsync(WalletOffer.Create(Guid.CreateVersion7(), authorisation.Id, Hash(code), now, expires), cancellationToken);

        var offer = new JsonObject
        {
            ["credential_issuer"] = signer.CredentialIssuer,
            ["credential_configuration_ids"] = new JsonArray(CredentialSigner.CredentialConfigurationId),
            ["grants"] = new JsonObject
            {
                [CredentialProtocol.PreAuthorizedCodeGrant] = new JsonObject { ["pre-authorized_code"] = code },
            },
        };
        return CredentialProtocol.CredentialOfferScheme + "?credential_offer=" + Uri.EscapeDataString(offer.ToJsonString());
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

    /// <summary>Token endpoint, pre-authorised code grant (OpenID4VCI 1.0 section 6). No tx_code in the pilot: the offer is shown only to the signed-in traveller.</summary>
    public async Task<WalletTokenResult> TokenAsync(string? grantType, string? code, CancellationToken cancellationToken)
    {
        if (grantType != CredentialProtocol.PreAuthorizedCodeGrant)
        {
            throw new CredentialException("unsupported_grant_type", "only the pre-authorised code grant is supported");
        }

        var now = timeProvider.GetUtcNow();
        var session = unitOfWork.Session;
        var codeHash = string.IsNullOrEmpty(code) ? null : Hash(code);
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

        var accessToken = Token();
        offer.RedeemedAt = now;
        offer.AccessTokenHash = Hash(accessToken);
        offer.AccessTokenExpiresAt = now + AccessTokenLifetime;
        await audit.AppendAsync(session, new AuditEntry("wallet", "wallet.offer-redeemed", AuditOutcomes.Succeeded, TargetType: nameof(Authorisation), TargetId: offer.AuthorisationId.ToString()), cancellationToken);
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
    /// Credential endpoint (OpenID4VCI 1.0 section 8): checks the access token, the key proof and its nonce,
    /// and that the authorisation is still active, then issues an SD-JWT VC bound to the proof's key.
    /// A fresh offer goes to the traveller so the credential can be added to another device.
    /// </summary>
    public async Task<string> IssueAsync(string? accessToken, WalletCredentialRequest request, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var session = unitOfWork.Session;
        var tokenHash = string.IsNullOrEmpty(accessToken) ? null : Hash(accessToken);
        var offer = tokenHash is null ? null : await session.Query<WalletOffer>().SingleOrDefaultAsync(o => o.AccessTokenHash == tokenHash, cancellationToken);
        if (offer is not null)
        {
            await session.LockAsync(offer, LockMode.Upgrade, cancellationToken);
        }

        if (offer is null || offer.AccessTokenExpiresAt <= now || offer.CredentialIssuedAt is not null)
        {
            throw new CredentialException("invalid_token", "the access token is not valid");
        }

        if (request.CredentialIdentifier is not null || request.CredentialConfigurationId != CredentialSigner.CredentialConfigurationId)
        {
            throw new CredentialException("unknown_credential_configuration", "unknown credential configuration");
        }

        if (request.Proofs?.Jwt is not { Count: 1 } proofs)
        {
            throw new CredentialException("invalid_credential_request", "exactly one jwt key proof is required");
        }

        var proof = await CredentialVerifier.VerifyProofAsync(proofs[0], signer.CredentialIssuer, now);
        var nonceHash = Hash(proof.Nonce);
        var nonce = await session.Query<WalletNonce>().SingleOrDefaultAsync(n => n.NonceHash == nonceHash, cancellationToken);
        if (nonce is null || nonce.UsedAt is not null || nonce.ExpiresAt <= now)
        {
            throw new CredentialException("invalid_nonce", "the c_nonce is unknown, used or expired");
        }

        nonce.UsedAt = now;
        var authorisation = await session.GetAsync<Authorisation>(offer.AuthorisationId, LockMode.Upgrade, cancellationToken);
        if (authorisation is null || authorisation.Status != AuthorisationStatus.Active || authorisation.ValidUntil <= now)
        {
            await audit.AppendAsync(session, new AuditEntry("wallet", "authorisation.wallet-issue-refused", AuditOutcomes.Denied, TargetType: nameof(Authorisation), TargetId: offer.AuthorisationId.ToString(), Reason: $"status {authorisation?.Status}"), cancellationToken);
            throw new CredentialException("credential_request_denied", "the authorisation is not active");
        }

        var application = await session.GetAsync<DestinationApplication>(authorisation.ApplicationId, cancellationToken);
        var package = caseStatus.ReadPackage(application);
        var documentNumber = authorisation.DocumentNumberProtected is { } protectedNumber ? caseStatus.Protector.Unprotect(protectedNumber) : package.Document.Number;
        await EnsureStatusIndexAsync(authorisation, cancellationToken);
        var credential = signer.SignSdJwtVc(authorisation, documentNumber, package.Applicant.GivenNames, package.Applicant.Surname, proof.HolderJwk, now);

        offer.CredentialIssuedAt = now;
        offer.HolderKeyThumbprint = proof.Thumbprint;
        await audit.AppendAsync(session, new AuditEntry("wallet", "authorisation.wallet-issued", AuditOutcomes.Succeeded, TargetType: nameof(Authorisation), TargetId: authorisation.Id.ToString(), Reason: $"holder key {proof.Thumbprint}", CorrelationId: application.HubDraftId.ToString()), cancellationToken);
        await caseStatus.NotifyHubAsync(application, new StatusExtras(
            NextAction: "Your authorisation was added to a wallet",
            CredentialJws: authorisation.CredentialJws,
            ValidUntil: authorisation.ValidUntil,
            TravellerStatus: DraftStatus.Granted,
            WalletOffer: await CreateOfferAsync(authorisation, cancellationToken)), cancellationToken);
        return credential;
    }

    /// <summary>The node's Token Status List: Active is VALID, Suspended is SUSPENDED, every other state is INVALID.</summary>
    public async Task<string> StatusListAsync(CancellationToken cancellationToken)
    {
        var rows = await unitOfWork.Session.Query<Authorisation>()
            .Where(a => a.StatusListIndex != null)
            .Select(a => new { Index = a.StatusListIndex!.Value, a.Status })
            .ToListAsync(cancellationToken);
        var size = Math.Max(MinimumStatusListSize, rows.Count == 0 ? 0 : rows.Max(r => r.Index) + 1);
        var statuses = new byte[size];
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
    public JsonObject IssuerMetadata() => new()
    {
        ["credential_issuer"] = signer.CredentialIssuer,
        ["credential_endpoint"] = signer.CredentialIssuer + "/oid4vci/credential",
        ["nonce_endpoint"] = signer.CredentialIssuer + "/oid4vci/nonce",
        ["display"] = new JsonArray(new JsonObject { ["name"] = "VNTI destination authorisation", ["locale"] = "en" }, new JsonObject { ["name"] = "تصريح الوجهة VNTI", ["locale"] = "ar" }),
        ["credential_configurations_supported"] = new JsonObject
        {
            [CredentialSigner.CredentialConfigurationId] = new JsonObject
            {
                ["format"] = CredentialProtocol.SdJwtVcFormat,
                ["vct"] = CredentialProtocol.AuthorisationVct,
                ["cryptographic_binding_methods_supported"] = new JsonArray("jwk"),
                ["credential_signing_alg_values_supported"] = new JsonArray("RS256"),
                ["proof_types_supported"] = new JsonObject { ["jwt"] = new JsonObject { ["proof_signing_alg_values_supported"] = new JsonArray("ES256") } },
            },
        },
    };

    /// <summary>OAuth authorisation server metadata (RFC 8414) for the pre-authorised code grant.</summary>
    public JsonObject AuthorizationServerMetadata() => new()
    {
        ["issuer"] = signer.CredentialIssuer,
        ["token_endpoint"] = signer.CredentialIssuer + "/oid4vci/token",
        ["grant_types_supported"] = new JsonArray(CredentialProtocol.PreAuthorizedCodeGrant),
        ["pre-authorized_grant_anonymous_access_supported"] = true,
    };

    /// <summary>SD-JWT VC issuer metadata (draft-ietf-oauth-sd-jwt-vc section 4): where verifiers find the issuer keys.</summary>
    public JsonObject JwtVcIssuerMetadata() => new()
    {
        ["issuer"] = signer.CredentialIssuer,
        ["jwks_uri"] = signer.CredentialIssuer + "/.well-known/credential-jwks.json",
    };

    private static string Token() => Microsoft.IdentityModel.Tokens.Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));

    private static string Hash(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
