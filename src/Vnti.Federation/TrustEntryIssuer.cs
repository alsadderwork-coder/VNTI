using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Vnti.Federation;

/// <summary>
/// Produces a signed trust entry. Run by a country (or, for the hub entry, by the operator) with its
/// root key under dual control at onboarding and at key rotation; never inside an application host.
/// </summary>
public static class TrustEntryIssuer
{
    public static string Sign(
        string authority,
        string deploymentId,
        string? countryCode,
        IEnumerable<JsonWebKey> publicKeys,
        DateTimeOffset notBefore,
        DateTimeOffset notAfter,
        SigningCredentials rootCredentials)
    {
        var keys = publicKeys.Select(k =>
        {
            if (k.HasPrivateKey)
            {
                throw new ArgumentException("Trust entries carry public keys only.", nameof(publicKeys));
            }

            return new Dictionary<string, object> { ["kty"] = k.Kty, ["kid"] = k.Kid, ["n"] = k.N, ["e"] = k.E, ["alg"] = k.Alg, ["use"] = "sig" };
        }).ToArray();

        var claims = new Dictionary<string, object>
        {
            [FederationProtocol.Claims.Authority] = authority,
            [FederationProtocol.Claims.DeploymentId] = deploymentId,
            [FederationProtocol.Claims.Keys] = keys,
        };
        if (countryCode is not null)
        {
            claims[FederationProtocol.Claims.Country] = countryCode;
        }

        return new JsonWebTokenHandler { SetDefaultTimesOnTokenCreation = false }.CreateToken(new SecurityTokenDescriptor
        {
            TokenType = FederationProtocol.TrustEntryType,
            IssuedAt = notBefore.UtcDateTime,
            NotBefore = notBefore.UtcDateTime,
            Expires = notAfter.UtcDateTime,
            Claims = claims,
            SigningCredentials = rootCredentials,
        });
    }
}
