using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Vnti.Contracts.Credentials;

/// <summary>A verified client attestation and its proof of possession: the client id (shared by every instance of the wallet) and the instance key.</summary>
public sealed record VerifiedClientAttestation(string ClientId, string InstanceKeyThumbprint, string? KeyStorage, string PopJti, DateTimeOffset ExpiresAt);

/// <summary>A verified key attestation: the attested holder keys (RFC 7638 thumbprints) and their storage level.</summary>
public sealed record VerifiedKeyAttestation(IReadOnlyList<string> AttestedKeyThumbprints, IReadOnlyList<string> KeyStorage, IReadOnlyList<string> UserAuthentication);

/// <summary>
/// OAuth 2.0 attestation-based client authentication (draft-ietf-oauth-attestation-based-client-auth-12, an
/// Internet-Draft: recheck before production) in the OpenID4VCI 1.0 Appendix E wallet attestation profile
/// (HAIP 1.0 section 4.4.1): the wallet provider signs a Client Attestation JWT for the wallet instance key with
/// its certificate in x5c; the wallet proves possession of that key per request with a Client Attestation PoP JWT.
/// </summary>
public static class ClientAttestation
{
    public const string Header = "OAuth-Client-Attestation";
    public const string PopHeader = "OAuth-Client-Attestation-PoP";
    public const string AttestationType = "oauth-client-attestation+jwt";
    public const string PopType = "oauth-client-attestation-pop+jwt";
    public const string InvalidError = "invalid_client_attestation";

    public static readonly TimeSpan PopWindow = TimeSpan.FromMinutes(5);

    /// <summary>Wallet provider side. <paramref name="clientId"/> is the same for every instance of the wallet (HAIP 4.4.1).</summary>
    public static string Create(string issuer, string clientId, JsonObject instanceJwk, string walletName, string? walletLink, string keyStorage, DateTimeOffset now, TimeSpan lifetime, SigningCredentials providerCredentials, IEnumerable<X509Certificate2> providerChain)
    {
        var payload = new JsonObject
        {
            ["iss"] = issuer,
            ["sub"] = clientId,
            ["iat"] = now.ToUnixTimeSeconds(),
            ["exp"] = (now + lifetime).ToUnixTimeSeconds(),
            ["cnf"] = new JsonObject { ["jwk"] = instanceJwk.DeepClone() },
            ["wallet_name"] = walletName,
            ["key_storage"] = new JsonArray(keyStorage),
        };
        if (walletLink is not null)
        {
            payload["wallet_link"] = walletLink;
        }

        return SdJwt.Sign(payload, providerCredentials, AttestationType, new Dictionary<string, object> { ["x5c"] = X509Trust.HeaderValue(providerChain) });
    }

    /// <summary>Wallet side: the PoP for one authorisation server (aud is its issuer identifier).</summary>
    public static string CreatePop(ECDsa instanceKey, string clientId, string audience, DateTimeOffset now, string? challenge = null)
    {
        var payload = new JsonObject
        {
            ["iss"] = clientId,
            ["aud"] = audience,
            ["jti"] = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(16)),
            ["iat"] = now.ToUnixTimeSeconds(),
        };
        if (challenge is not null)
        {
            payload["challenge"] = challenge;
        }

        return SdJwt.Sign(payload, Holder.HolderCredentials(instanceKey), PopType);
    }

    /// <summary>
    /// Authorisation server side: the attestation is signed by a wallet provider certificate under a pinned root,
    /// is current, names a client and an instance key; the PoP is signed by that key, for this server, recent.
    /// The caller checks the PoP jti for replay and that client_id, when sent, equals the attested client id.
    /// </summary>
    public static async Task<VerifiedClientAttestation> VerifyAsync(string? attestation, string? pop, string audience, IEnumerable<X509Certificate2> providerRoots, DateTimeOffset now)
    {
        if (string.IsNullOrEmpty(attestation) || string.IsNullOrEmpty(pop))
        {
            throw new CredentialException(InvalidError, "client attestation and its PoP are required");
        }

        var providerKey = X509Trust.KeyFor(attestation, providerRoots, now, null, InvalidError);
        var attested = await new JsonWebTokenHandler().ValidateTokenAsync(attestation, new TokenValidationParameters
        {
            IssuerSigningKey = providerKey,
            ValidTypes = [AttestationType],
            ValidAlgorithms = [SecurityAlgorithms.EcdsaSha256],
            ValidateIssuer = false,
            ValidateAudience = false,
            RequireExpirationTime = true,
            LifetimeValidator = (_, expires, _, _) => expires is not null && expires.Value > now.UtcDateTime,
        });
        if (!attested.IsValid)
        {
            throw new CredentialException(InvalidError, "the client attestation signature, type or lifetime is not valid");
        }

        var claims = SdJwt.PayloadOf((JsonWebToken)attested.SecurityToken);
        var clientId = claims["sub"]?.GetValue<string>();
        if (string.IsNullOrEmpty(clientId))
        {
            throw new CredentialException(InvalidError, "the client attestation names no client");
        }

        var instanceJwk = claims["cnf"]?["jwk"] as JsonObject ?? throw new CredentialException(InvalidError, "the client attestation names no instance key");
        var instanceKey = EcJwk.ReadPublic(instanceJwk);
        var proven = await new JsonWebTokenHandler().ValidateTokenAsync(pop, new TokenValidationParameters
        {
            IssuerSigningKey = instanceKey,
            ValidTypes = [PopType],
            ValidAlgorithms = [SecurityAlgorithms.EcdsaSha256],
            ValidAudience = audience,
            ValidateIssuer = false,
            ValidateLifetime = false,
            RequireExpirationTime = false,
        });
        if (!proven.IsValid)
        {
            throw new CredentialException(InvalidError, "the client attestation PoP signature, type or audience is not valid");
        }

        var popClaims = SdJwt.PayloadOf((JsonWebToken)proven.SecurityToken);
        var jti = popClaims["jti"]?.GetValue<string>();
        var iat = popClaims["iat"]?.GetValue<long>();
        if (string.IsNullOrEmpty(jti) || jti.Length > 256 || iat is null || (now - DateTimeOffset.FromUnixTimeSeconds(iat.Value)).Duration() > PopWindow)
        {
            throw new CredentialException(InvalidError, "the client attestation PoP needs a jti and a recent iat");
        }

        var storage = claims["key_storage"] is JsonArray s && s.Count > 0 ? s[0]?.GetValue<string>() : null;
        return new VerifiedClientAttestation(clientId, EcJwk.Thumbprint(instanceJwk), storage, jti, DateTimeOffset.FromUnixTimeSeconds(claims["exp"]!.GetValue<long>()));
    }
}

/// <summary>
/// Key attestations (OpenID4VCI 1.0 Appendix D, HAIP 1.0 section 4.5.1): the wallet provider states that the
/// listed holder keys live in a key store of a given attack-potential resistance. The wallet puts it into the
/// jwt key proof's header as key_attestation; the proof must be signed by one of the attested keys.
/// </summary>
public static class KeyAttestation
{
    public const string Type = "key-attestation+jwt";
    public const string ProofHeader = "key_attestation";

    /// <summary>Attack potential resistance values (ISO/IEC 18045) as OpenID4VCI 1.0 Appendix D.2 names them.</summary>
    public const string High = "iso_18045_high";
    public const string Moderate = "iso_18045_moderate";
    public const string EnhancedBasic = "iso_18045_enhanced-basic";
    public const string Basic = "iso_18045_basic";

    /// <summary>VNTI's value for keys without hardware protection (emulators in development); never accepted in production.</summary>
    public const string Software = "software";

    public static string Create(string issuer, IEnumerable<JsonObject> attestedKeys, string keyStorage, IEnumerable<string> userAuthentication, DateTimeOffset now, TimeSpan lifetime, string? nonce, SigningCredentials providerCredentials, IEnumerable<X509Certificate2> providerChain)
    {
        var payload = new JsonObject
        {
            ["iss"] = issuer,
            ["iat"] = now.ToUnixTimeSeconds(),
            ["exp"] = (now + lifetime).ToUnixTimeSeconds(),
            ["attested_keys"] = new JsonArray(attestedKeys.Select(k => (JsonNode)k.DeepClone()).ToArray()),
            ["key_storage"] = new JsonArray(keyStorage),
            ["user_authentication"] = new JsonArray(userAuthentication.Select(u => (JsonNode)u).ToArray()),
        };
        if (nonce is not null)
        {
            payload["nonce"] = nonce;
        }

        return SdJwt.Sign(payload, providerCredentials, Type, new Dictionary<string, object> { ["x5c"] = X509Trust.HeaderValue(providerChain) });
    }

    public static async Task<VerifiedKeyAttestation> VerifyAsync(string attestation, IEnumerable<X509Certificate2> providerRoots, DateTimeOffset now)
    {
        var key = X509Trust.KeyFor(attestation, providerRoots, now, null, "invalid_proof");
        var result = await new JsonWebTokenHandler().ValidateTokenAsync(attestation, new TokenValidationParameters
        {
            IssuerSigningKey = key,
            ValidTypes = [Type],
            ValidAlgorithms = [SecurityAlgorithms.EcdsaSha256],
            ValidateIssuer = false,
            ValidateAudience = false,
            RequireExpirationTime = true,
            LifetimeValidator = (_, expires, _, _) => expires is not null && expires.Value > now.UtcDateTime,
        });
        if (!result.IsValid)
        {
            throw new CredentialException("invalid_proof", "the key attestation signature, type or lifetime is not valid");
        }

        var claims = SdJwt.PayloadOf((JsonWebToken)result.SecurityToken);
        var keys = (claims["attested_keys"] as JsonArray ?? []).Select(k => EcJwk.Thumbprint(k as JsonObject ?? throw new CredentialException("invalid_proof", "an attested key is not a JWK"))).ToList();
        if (keys.Count == 0)
        {
            throw new CredentialException("invalid_proof", "the key attestation attests no key");
        }

        static IReadOnlyList<string> Strings(JsonNode? node) => (node as JsonArray ?? []).Select(n => n!.GetValue<string>()).ToList();
        return new VerifiedKeyAttestation(keys, Strings(claims["key_storage"]), Strings(claims["user_authentication"]));
    }

    /// <summary>Order of key storage levels, weakest first, for a deployment's minimum.</summary>
    public static int Rank(string? keyStorage) => keyStorage switch
    {
        High => 4,
        Moderate => 3,
        EnhancedBasic => 2,
        Basic => 1,
        _ => 0,
    };
}
