using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Vnti.Contracts.Credentials;

/// <summary>A verified DPoP proof: the RFC 7638 thumbprint of its key (the access token's cnf.jkt) and its jti for replay checks.</summary>
public sealed record VerifiedDpopProof(string Thumbprint, string Jti, string? Nonce, DateTimeOffset IssuedAt);

/// <summary>
/// OAuth 2.0 Demonstrating Proof of Possession (RFC 9449), ES256 only (HAIP 1.0 sections 4 and 7). The client
/// signs a fresh proof per request over the method and URI (and the access token hash when it presents one);
/// the server binds the access token to the proof key and may require a nonce it issued.
/// </summary>
public static class Dpop
{
    public const string ProofType = "dpop+jwt";
    public const string TokenType = "DPoP";
    public const string Header = "DPoP";
    public const string NonceHeader = "DPoP-Nonce";
    public const string UseNonceError = "use_dpop_nonce";
    public const string InvalidProofError = "invalid_dpop_proof";

    /// <summary>How far a proof's iat may be from the server's clock (RFC 9449 section 11.1 leaves the window to the server).</summary>
    public static readonly TimeSpan IatWindow = TimeSpan.FromMinutes(5);

    /// <summary>Client side: a proof for one request (RFC 9449 section 4.2).</summary>
    public static string CreateProof(ECDsa key, string method, string uri, DateTimeOffset now, string? accessToken = null, string? nonce = null)
    {
        ArgumentNullException.ThrowIfNull(key);
        var payload = new JsonObject
        {
            ["jti"] = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(16)),
            ["htm"] = method,
            ["htu"] = NormaliseUri(uri),
            ["iat"] = now.ToUnixTimeSeconds(),
        };
        if (accessToken is not null)
        {
            payload["ath"] = AccessTokenHash(accessToken);
        }

        if (nonce is not null)
        {
            payload["nonce"] = nonce;
        }

        var header = new Dictionary<string, object> { ["jwk"] = EcJwk.PublicJwk(key).ToDictionary(p => p.Key, p => (object)p.Value!.GetValue<string>()) };
        return SdJwt.Sign(payload, Holder.HolderCredentials(key), ProofType, header);
    }

    /// <summary>
    /// Server side (RFC 9449 section 4.3): one well-formed ES256 proof with a public jwk, matching method and URI,
    /// a recent iat, the hash of the presented access token when there is one, and the bound key when the token is
    /// bound. The caller checks jti replay and, when it requires one, the nonce.
    /// </summary>
    public static async Task<VerifiedDpopProof> VerifyAsync(string? proof, string method, string uri, DateTimeOffset now, string? accessToken = null, string? boundThumbprint = null)
    {
        if (string.IsNullOrEmpty(proof) || proof.Contains(',', StringComparison.Ordinal))
        {
            throw new CredentialException(InvalidProofError, "exactly one DPoP proof is required");
        }

        JsonWebToken unverified;
        try
        {
            unverified = new JsonWebToken(proof);
        }
        catch (ArgumentException)
        {
            throw new CredentialException(InvalidProofError, "the DPoP proof is not a JWT");
        }

        if (!unverified.TryGetHeaderValue<JsonElement>("jwk", out var jwkElement) || jwkElement.ValueKind != JsonValueKind.Object)
        {
            throw new CredentialException(InvalidProofError, "the DPoP proof must carry its key in the jwk header");
        }

        var jwk = JsonNode.Parse(jwkElement.GetRawText())!.AsObject();
        ECDsaSecurityKey key;
        try
        {
            key = EcJwk.ReadPublic(jwk);
        }
        catch (CredentialException)
        {
            throw new CredentialException(InvalidProofError, "the DPoP key must be a public P-256 key");
        }

        var result = await new JsonWebTokenHandler().ValidateTokenAsync(proof, new TokenValidationParameters
        {
            IssuerSigningKey = key,
            ValidTypes = [ProofType],
            ValidAlgorithms = [SecurityAlgorithms.EcdsaSha256],
            ValidateIssuer = false,
            ValidateAudience = false,
            ValidateLifetime = false,
            RequireExpirationTime = false,
        });
        if (!result.IsValid)
        {
            throw new CredentialException(InvalidProofError, "the DPoP proof signature, type or algorithm is not valid");
        }

        var payload = SdJwt.PayloadOf((JsonWebToken)result.SecurityToken);
        var jti = payload["jti"]?.GetValue<string>();
        var iat = payload["iat"]?.GetValue<long>();
        if (string.IsNullOrEmpty(jti) || jti.Length > 256 || iat is null)
        {
            throw new CredentialException(InvalidProofError, "jti and iat are required");
        }

        var issuedAt = DateTimeOffset.FromUnixTimeSeconds(iat.Value);
        if ((now - issuedAt).Duration() > IatWindow)
        {
            throw new CredentialException(InvalidProofError, "the DPoP proof is not recent");
        }

        if (payload["htm"]?.GetValue<string>() != method || payload["htu"]?.GetValue<string>() is not { } htu || NormaliseUri(htu) != NormaliseUri(uri))
        {
            throw new CredentialException(InvalidProofError, "the DPoP proof is for another request");
        }

        if (accessToken is not null && payload["ath"]?.GetValue<string>() != AccessTokenHash(accessToken))
        {
            throw new CredentialException(InvalidProofError, "ath does not match the access token");
        }

        var thumbprint = EcJwk.Thumbprint(jwk);
        if (boundThumbprint is not null && !CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(thumbprint), Encoding.ASCII.GetBytes(boundThumbprint)))
        {
            throw new CredentialException("invalid_token", "the access token is bound to another key");
        }

        return new VerifiedDpopProof(thumbprint, jti, payload["nonce"]?.GetValue<string>(), issuedAt);
    }

    /// <summary>ath: base64url SHA-256 of the ASCII access token (RFC 9449 section 4.2).</summary>
    public static string AccessTokenHash(string accessToken) => Base64UrlEncoder.Encode(SHA256.HashData(Encoding.ASCII.GetBytes(accessToken)));

    /// <summary>htu compares without query and fragment (RFC 9449 section 4.3, check 9), scheme and host case-insensitively.</summary>
    public static string NormaliseUri(string uri)
    {
        if (!Uri.TryCreate(uri, UriKind.Absolute, out var parsed))
        {
            throw new CredentialException(InvalidProofError, "htu is not an absolute URI");
        }

        return parsed.GetLeftPart(UriPartial.Path);
    }
}
