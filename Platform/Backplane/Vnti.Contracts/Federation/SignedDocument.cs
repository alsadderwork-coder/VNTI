using System.Text.Json;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Vnti.Contracts.Federation;

/// <summary>
/// A signed JSON document that is not a message (ADR-032): the operator's platform fee schedule (signed by the
/// operator root) and a node's platform settlement statement (signed by the node's federation key). The payload sits
/// in one claim; the type header says what it is, so one kind cannot be replayed as another.
/// </summary>
public static class SignedDocument
{
    public const string PlatformStatementType = "vnti-platform-statement+jwt";

    public static string Sign(string type, string issuer, JsonElement payload, DateTimeOffset issuedAt, DateTimeOffset? expires, SigningCredentials credentials)
    {
        var descriptor = new SecurityTokenDescriptor
        {
            TokenType = type,
            Issuer = issuer,
            IssuedAt = issuedAt.UtcDateTime,
            NotBefore = issuedAt.UtcDateTime,
            Claims = new Dictionary<string, object> { [FederationProtocol.Claims.Payload] = payload },
            SigningCredentials = credentials,
        };
        if (expires is { } e)
        {
            descriptor.Expires = e.UtcDateTime;
        }

        return new JsonWebTokenHandler { SetDefaultTimesOnTokenCreation = false }.CreateToken(descriptor);
    }

    /// <summary>Verifies type, issuer, signature and (when present) expiry. Returns the payload, or the reason it was refused.</summary>
    public static async Task<(JsonElement? Payload, string? Problem)> VerifyAsync(string document, string type, string issuer, IReadOnlyList<SecurityKey> keys, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        if (keys.Count == 0)
        {
            return (null, $"no trusted key for '{issuer}'");
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var result = await new JsonWebTokenHandler().ValidateTokenAsync(document, new TokenValidationParameters
        {
            ValidIssuer = issuer,
            ValidateAudience = false,
            ValidTypes = [type],
            ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
            IssuerSigningKeys = keys,
            RequireExpirationTime = false,
            LifetimeValidator = (notBefore, expires, _, _) => (expires is null || now <= expires.Value + FederationProtocol.ClockSkew) && (notBefore is null || now + FederationProtocol.ClockSkew >= notBefore.Value),
        });
        if (!result.IsValid)
        {
            return (null, "signature, type or lifetime is not valid");
        }

        return ((JsonWebToken)result.SecurityToken).TryGetPayloadValue<JsonElement>(FederationProtocol.Claims.Payload, out var payload)
            ? (payload, null)
            : (null, "document has no payload");
    }
}
