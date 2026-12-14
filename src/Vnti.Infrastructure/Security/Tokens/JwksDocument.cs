using System.Text.Json.Serialization;
using Microsoft.IdentityModel.Tokens;

namespace Vnti.Infrastructure.Security.Tokens;

/// <summary>Public JWKS (RFC 7517) for one issuer. Only kty, use, alg, kid, n and e are emitted.</summary>
public sealed record JwksDocument([property: JsonPropertyName("keys")] IReadOnlyList<PublicJwk> Keys)
{
    public static JwksDocument From(IEnumerable<RsaSecurityKey> keys) => new(keys.Select(PublicJwk.From).ToList());
}

public sealed record PublicJwk(
    [property: JsonPropertyName("kty")] string Kty,
    [property: JsonPropertyName("use")] string Use,
    [property: JsonPropertyName("alg")] string Alg,
    [property: JsonPropertyName("kid")] string Kid,
    [property: JsonPropertyName("n")] string N,
    [property: JsonPropertyName("e")] string E)
{
    public static PublicJwk From(RsaSecurityKey key)
    {
        var parameters = key.Rsa is not null ? key.Rsa.ExportParameters(false) : key.Parameters;
        return new PublicJwk(
            "RSA",
            "sig",
            SecurityAlgorithms.RsaSha256,
            key.KeyId,
            Base64UrlEncoder.Encode(parameters.Modulus),
            Base64UrlEncoder.Encode(parameters.Exponent));
    }

    public JsonWebKey ToJsonWebKey() => new()
    {
        Kty = Kty,
        Use = Use,
        Alg = Alg,
        Kid = Kid,
        N = N,
        E = E,
    };
}
