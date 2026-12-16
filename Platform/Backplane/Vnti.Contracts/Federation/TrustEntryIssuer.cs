using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Vnti.Contracts.Federation;

/// <summary>
/// Produces a signed trust entry. Run by a country (or, for the home entry, by the operator) with its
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

            // ADR-037: a node may also publish a P-256 key for sealed destination answers (use "enc", alg ECDH-ES).
            return k.Kty == JsonWebAlgorithmsKeyTypes.EllipticCurve
                ? new Dictionary<string, object> { ["kty"] = k.Kty, ["kid"] = k.Kid, ["crv"] = k.Crv, ["x"] = k.X, ["y"] = k.Y, ["alg"] = k.Alg, ["use"] = k.Use ?? "sig" }
                : new Dictionary<string, object> { ["kty"] = k.Kty, ["kid"] = k.Kid, ["n"] = k.N, ["e"] = k.E, ["alg"] = k.Alg, ["use"] = "sig" };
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

    /// <summary>
    /// Produces a signed revocation of key ids of one deployment. Signed by the same root that may sign the
    /// deployment's entry. Permanent: a revoked key id is never trusted again for that deployment.
    /// </summary>
    public static string Revoke(string authority, string deploymentId, string? countryCode, IEnumerable<string> keyIds, DateTimeOffset issuedAt, SigningCredentials rootCredentials)
    {
        var kids = keyIds.ToArray();
        if (kids.Length == 0)
        {
            throw new ArgumentException("A revocation lists at least one key id.", nameof(keyIds));
        }

        var claims = new Dictionary<string, object>
        {
            [FederationProtocol.Claims.Authority] = authority,
            [FederationProtocol.Claims.DeploymentId] = deploymentId,
            [FederationProtocol.Claims.RevokedKeyIds] = kids,
        };
        if (countryCode is not null)
        {
            claims[FederationProtocol.Claims.Country] = countryCode;
        }

        return new JsonWebTokenHandler { SetDefaultTimesOnTokenCreation = false }.CreateToken(new SecurityTokenDescriptor
        {
            TokenType = FederationProtocol.TrustRevocationType,
            IssuedAt = issuedAt.UtcDateTime,
            Claims = claims,
            SigningCredentials = rootCredentials,
        });
    }
}
