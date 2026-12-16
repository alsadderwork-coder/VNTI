using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Vnti.Contracts.Credentials;

/// <summary>
/// Proof that a wallet holds a software key (no hardware attestation): a JWT signed by the key over the wallet
/// provider's challenge. Accepted only where a deployment allows software keys (pilot, CI, emulators; ADR-027).
/// </summary>
public static class KeyPossessionProof
{
    public const string Type = "vnti-key-proof+jwt";

    public static string Create(ECDsa key, string challenge, DateTimeOffset now) =>
        SdJwt.Sign(new JsonObject { ["nonce"] = challenge, ["iat"] = now.ToUnixTimeSeconds() }, Holder.HolderCredentials(key), Type);

    /// <summary>Checks the proof is signed by <paramref name="jwk"/>, carries the challenge and is recent; returns the public JWK.</summary>
    public static async Task<JsonObject> VerifyAsync(JsonObject jwk, string? proof, string challenge, DateTimeOffset now, TimeSpan window)
    {
        var key = EcJwk.ReadPublic(jwk);
        var result = string.IsNullOrEmpty(proof) ? null : await new JsonWebTokenHandler().ValidateTokenAsync(proof, new TokenValidationParameters
        {
            IssuerSigningKey = key,
            ValidTypes = [Type],
            ValidAlgorithms = [SecurityAlgorithms.EcdsaSha256],
            ValidateIssuer = false,
            ValidateAudience = false,
            ValidateLifetime = false,
            RequireExpirationTime = false,
        });
        var payload = result is { IsValid: true } ? SdJwt.PayloadOf((JsonWebToken)result.SecurityToken) : null;
        var iat = payload?["iat"]?.GetValue<long>();
        if (payload is null || payload["nonce"]?.GetValue<string>() != challenge || iat is null || (now - DateTimeOffset.FromUnixTimeSeconds(iat.Value)).Duration() > window)
        {
            throw new CredentialException("invalid_proof", "the key proof must be signed by the key over the challenge");
        }

        return EcJwk.PublicJwk(key.ECDsa);
    }
}
