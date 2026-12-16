using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Vnti.Contracts.Credentials;

/// <summary>A verified OpenID4VCI key proof: the holder's public key and the nonce it answered.</summary>
/// <summary>A verified jwt key proof; <c>KeyAttestation</c> is the unverified key_attestation header (OpenID4VCI 1.0 Appendix D) for the issuer to check.</summary>
public sealed record VerifiedProof(JsonObject HolderJwk, string Thumbprint, string Nonce, string? KeyAttestation = null);

/// <summary>The status reference of a credential (draft-ietf-oauth-status-list section 6.2).</summary>
public sealed record StatusReference(string Uri, int Index);

/// <summary>An issued credential the wallet has verified: its claims and the thumbprint of the key it is bound to.</summary>
public sealed record VerifiedCredential(VerifiedPresentation Claims, string HolderThumbprint);

/// <summary>A verified presentation: the always-visible claims, the claims the holder chose to disclose, and where to check status.</summary>
public sealed record VerifiedPresentation(string Issuer, string Vct, DateTimeOffset? ValidFrom, DateTimeOffset? ValidUntil, IReadOnlyDictionary<string, JsonNode?> Visible, IReadOnlyDictionary<string, JsonNode?> Disclosed, StatusReference? Status);

public static class CredentialVerifier
{
    /// <summary>How far a proof or KB-JWT iat may be from the verifier's clock.</summary>
    public static readonly TimeSpan IatWindow = TimeSpan.FromMinutes(5);

    private static readonly string[] HolderAlgorithms = [SecurityAlgorithms.EcdsaSha256];
    private static readonly string[] IssuerAlgorithms = [SecurityAlgorithms.RsaSha256, SecurityAlgorithms.EcdsaSha256];
    private static readonly HashSet<string> RegisteredClaims = ["iss", "iat", "nbf", "exp", "vct", "cnf", "status", "_sd", "_sd_alg"];

    /// <summary>Checks an OpenID4VCI jwt key proof. The caller checks that the nonce is one it issued and has not been used.</summary>
    public static async Task<VerifiedProof> VerifyProofAsync(string proof, string credentialIssuer, DateTimeOffset now)
    {
        JsonWebToken unverified;
        try
        {
            unverified = new JsonWebToken(proof);
        }
        catch (ArgumentException)
        {
            throw new CredentialException("invalid_proof", "the proof is not a JWT");
        }

        if (!unverified.TryGetHeaderValue<JsonElement>("jwk", out var jwkElement) || jwkElement.ValueKind != JsonValueKind.Object)
        {
            throw new CredentialException("invalid_proof", "the proof must carry the holder key in the jwk header");
        }

        var jwk = JsonNode.Parse(jwkElement.GetRawText())!.AsObject();
        var key = EcJwk.ReadPublic(jwk);
        var result = await new JsonWebTokenHandler().ValidateTokenAsync(proof, new TokenValidationParameters
        {
            IssuerSigningKey = key,
            ValidTypes = [CredentialProtocol.ProofType],
            ValidAlgorithms = HolderAlgorithms,
            ValidAudience = credentialIssuer,
            ValidateIssuer = false,
            ValidateLifetime = false,
            RequireExpirationTime = false,
        });
        if (!result.IsValid)
        {
            throw new CredentialException("invalid_proof", "the proof signature, type or audience is not valid");
        }

        var payload = SdJwt.PayloadOf((JsonWebToken)result.SecurityToken);
        RequireRecent(payload, now, "invalid_proof");
        var nonce = payload["nonce"]?.GetValue<string>();
        if (string.IsNullOrEmpty(nonce))
        {
            throw new CredentialException("invalid_proof", "the proof does not contain a c_nonce value");
        }

        var keyAttestation = unverified.TryGetHeaderValue<string>(KeyAttestation.ProofHeader, out var attestation) ? attestation : null;
        return new VerifiedProof(EcJwk.PublicJwk(key.ECDsa), EcJwk.Thumbprint(jwk), nonce, keyAttestation);
    }

    /// <summary>
    /// Verifies an SD-JWT VC presentation: issuer signature, type, validity, vct, disclosures, and the
    /// Key Binding JWT (holder key from cnf, audience, nonce, iat, sd_hash). Status is returned, not checked.
    /// </summary>
    public static Task<VerifiedPresentation> VerifyPresentationAsync(string presentation, IEnumerable<SecurityKey> issuerKeys, string expectedIssuer, string expectedVct, string audience, string nonce, DateTimeOffset now) =>
        VerifyPresentationAsync(presentation, IssuerTrust.FromKeys(issuerKeys), expectedIssuer, expectedVct, audience, nonce, now);

    public static async Task<VerifiedPresentation> VerifyPresentationAsync(string presentation, IssuerTrust issuerTrust, string expectedIssuer, string expectedVct, string audience, string nonce, DateTimeOffset now)
    {
        var parts = SdJwtParts.Parse(presentation);
        if (parts.KeyBindingJwt is null)
        {
            throw new CredentialException("invalid_presentation", "a Key Binding JWT is required");
        }

        var (payload, result) = await VerifyIssuerPartAsync(parts, issuerTrust, expectedIssuer, expectedVct, now);
        var holderKey = EcJwk.ReadPublic(payload["cnf"]?["jwk"]);
        var kb = await new JsonWebTokenHandler().ValidateTokenAsync(parts.KeyBindingJwt, new TokenValidationParameters
        {
            IssuerSigningKey = holderKey,
            ValidTypes = [CredentialProtocol.KeyBindingType],
            ValidAlgorithms = HolderAlgorithms,
            ValidAudience = audience,
            ValidateIssuer = false,
            ValidateLifetime = false,
            RequireExpirationTime = false,
        });
        if (!kb.IsValid)
        {
            throw new CredentialException("invalid_presentation", "the Key Binding JWT signature, type or audience is not valid");
        }

        var kbPayload = SdJwt.PayloadOf((JsonWebToken)kb.SecurityToken);
        RequireRecent(kbPayload, now, "invalid_presentation");
        if (kbPayload["nonce"]?.GetValue<string>() != nonce)
        {
            throw new CredentialException("invalid_presentation", "the presentation answers another nonce");
        }

        if (kbPayload["sd_hash"]?.GetValue<string>() != SdJwt.Digest(parts.WithoutKeyBinding))
        {
            throw new CredentialException("invalid_presentation", "sd_hash does not match the presented SD-JWT");
        }

        return result;
    }

    /// <summary>
    /// Wallet side: verifies an issued SD-JWT VC before it is stored (issuer signature, type, validity, vct,
    /// every disclosure) and returns its claims with the RFC 7638 thumbprint of the holder key in cnf, so the
    /// wallet can confirm the credential is bound to the key it proved.
    /// </summary>
    public static Task<VerifiedCredential> VerifyIssuedAsync(string sdJwt, IEnumerable<SecurityKey> issuerKeys, string expectedIssuer, string expectedVct, DateTimeOffset now) =>
        VerifyIssuedAsync(sdJwt, IssuerTrust.FromKeys(issuerKeys), expectedIssuer, expectedVct, now);

    public static async Task<VerifiedCredential> VerifyIssuedAsync(string sdJwt, IssuerTrust issuerTrust, string expectedIssuer, string expectedVct, DateTimeOffset now)
    {
        var parts = SdJwtParts.Parse(sdJwt);
        if (parts.KeyBindingJwt is not null)
        {
            throw new CredentialException("invalid_credential", "an issued credential carries no Key Binding JWT");
        }

        var (payload, result) = await VerifyIssuerPartAsync(parts, issuerTrust, expectedIssuer, expectedVct, now);
        var cnf = payload["cnf"]?["jwk"] as JsonObject ?? throw new CredentialException("invalid_credential", "the credential is not key bound");
        EcJwk.ReadPublic(cnf);
        return new VerifiedCredential(result, EcJwk.Thumbprint(cnf));
    }

    private static async Task<(JsonObject Payload, VerifiedPresentation Result)> VerifyIssuerPartAsync(SdJwtParts parts, IssuerTrust issuerTrust, string expectedIssuer, string expectedVct, DateTimeOffset now)
    {
        var issuerKeys = issuerTrust.KeysFor(parts.IssuerJwt, now, expectedIssuer, "invalid_credential");
        var issued = await new JsonWebTokenHandler().ValidateTokenAsync(parts.IssuerJwt, new TokenValidationParameters
        {
            IssuerSigningKeys = issuerKeys,
            ValidTypes = [CredentialProtocol.SdJwtVcType],
            ValidAlgorithms = IssuerAlgorithms,
            ValidIssuer = expectedIssuer,
            ValidateAudience = false,
            RequireExpirationTime = true,
            LifetimeValidator = (notBefore, expires, _, _) => (notBefore is null || notBefore.Value <= now.UtcDateTime.AddMinutes(1)) && expires is not null && expires.Value > now.UtcDateTime,
        });
        if (!issued.IsValid)
        {
            throw new CredentialException("invalid_credential", $"the credential is not valid: {issued.Exception?.GetType().Name}");
        }

        var payload = SdJwt.PayloadOf((JsonWebToken)issued.SecurityToken);
        if (payload["vct"]?.GetValue<string>() != expectedVct)
        {
            throw new CredentialException("invalid_credential", "unexpected credential type");
        }

        var disclosed = SdJwt.ResolveDisclosures(payload, parts.Disclosures);
        var visible = payload.Where(p => !RegisteredClaims.Contains(p.Key)).ToDictionary(p => p.Key, p => p.Value?.DeepClone());
        var status = payload["status"]?["status_list"] is JsonObject s ? new StatusReference(s["uri"]!.GetValue<string>(), s["idx"]!.GetValue<int>()) : null;
        return (payload, new VerifiedPresentation(
            expectedIssuer,
            expectedVct,
            payload["nbf"] is { } nbf ? DateTimeOffset.FromUnixTimeSeconds(nbf.GetValue<long>()) : null,
            payload["exp"] is { } exp ? DateTimeOffset.FromUnixTimeSeconds(exp.GetValue<long>()) : null,
            visible,
            disclosed,
            status));
    }

    private static void RequireRecent(JsonObject payload, DateTimeOffset now, string code)
    {
        var iat = payload["iat"]?.GetValue<long>() ?? throw new CredentialException(code, "iat is missing");
        if (Math.Abs((now - DateTimeOffset.FromUnixTimeSeconds(iat)).TotalSeconds) > IatWindow.TotalSeconds)
        {
            throw new CredentialException(code, "iat is outside the accepted window");
        }
    }
}
