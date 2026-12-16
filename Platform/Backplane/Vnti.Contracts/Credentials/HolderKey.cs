using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.IdentityModel.Tokens;

namespace Vnti.Contracts.Credentials;

/// <summary>P-256 public keys as JWKs (RFC 7517) and their RFC 7638 thumbprints. Private parameters are never written.</summary>
public static class EcJwk
{
    public static JsonObject PublicJwk(ECDsa key)
    {
        var p = key.ExportParameters(includePrivateParameters: false);
        if (p.Curve.Oid.Value != ECCurve.NamedCurves.nistP256.Oid.Value)
        {
            throw new CredentialException("invalid_proof", "holder keys must be P-256");
        }

        return new JsonObject
        {
            ["kty"] = "EC",
            ["crv"] = "P-256",
            ["x"] = Base64UrlEncoder.Encode(p.Q.X),
            ["y"] = Base64UrlEncoder.Encode(p.Q.Y),
        };
    }

    /// <summary>Reads a public P-256 JWK; a JWK that carries a private key ("d") is rejected.</summary>
    public static ECDsaSecurityKey ReadPublic(JsonNode? jwk)
    {
        if (jwk is not JsonObject o || o["kty"]?.GetValue<string>() != "EC" || o["crv"]?.GetValue<string>() != "P-256" || o.ContainsKey("d"))
        {
            throw new CredentialException("invalid_proof", "a public P-256 JWK is required");
        }

        try
        {
            var key = ECDsa.Create(new ECParameters
            {
                Curve = ECCurve.NamedCurves.nistP256,
                Q = new ECPoint { X = Base64UrlEncoder.DecodeBytes(o["x"]!.GetValue<string>()), Y = Base64UrlEncoder.DecodeBytes(o["y"]!.GetValue<string>()) },
            });
            return new ECDsaSecurityKey(key);
        }
        catch (Exception e) when (e is CryptographicException or FormatException or NullReferenceException or InvalidOperationException)
        {
            throw new CredentialException("invalid_proof", "the JWK is not a valid P-256 point");
        }
    }

    /// <summary>RFC 7638 thumbprint: sha-256 over the required members in lexicographic order.</summary>
    public static string Thumbprint(JsonObject jwk)
    {
        var canonical = $"{{\"crv\":\"{jwk["crv"]}\",\"kty\":\"{jwk["kty"]}\",\"x\":\"{jwk["x"]}\",\"y\":\"{jwk["y"]}\"}}";
        return Base64UrlEncoder.Encode(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }
}
