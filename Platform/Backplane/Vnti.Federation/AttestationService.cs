using System.Text.Json;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Vnti.Federation;

/// <summary>
/// Signed answers between deployments that pass through an intermediary (the hub). Signed with the
/// sender's federation key, checked against the trust registry, typed differently from envelopes so
/// one can never be replayed as the other.
/// </summary>
public sealed class AttestationService(string deploymentId, SigningCredentials credentials, TrustRegistry registry, TimeProvider timeProvider)
{
    public const string AttestationType = "vnti-attestation+jwt";
    public const string BodyClaim = "vnti_attestation";

    /// <summary>Attestations are records the receiver keeps; they stay checkable for this long.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(365);

    private readonly JsonWebTokenHandler _handler = new() { SetDefaultTimesOnTokenCreation = false };

    public string Sign(string audience, string tokenId, JsonElement body)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(audience);
        ArgumentException.ThrowIfNullOrWhiteSpace(tokenId);
        var now = timeProvider.GetUtcNow().UtcDateTime;
        return _handler.CreateToken(new SecurityTokenDescriptor
        {
            TokenType = AttestationType,
            Issuer = deploymentId,
            Audience = audience,
            IssuedAt = now,
            NotBefore = now,
            Expires = now + Lifetime,
            SigningCredentials = credentials,
            Claims = new Dictionary<string, object>
            {
                [JwtRegisteredClaimNames.Jti] = tokenId,
                [BodyClaim] = body.Clone(),
            },
        });
    }

    /// <summary>Returns the body when the attestation is valid, otherwise the reason it is not.</summary>
    public async Task<(JsonElement? Body, string? Problem)> VerifyAsync(string attestation, string issuer, string tokenId)
    {
        var keys = registry.KeysFor(issuer);
        if (keys.Count == 0)
        {
            return (null, $"no trusted keys for '{issuer}'");
        }

        var result = await _handler.ValidateTokenAsync(attestation, new TokenValidationParameters
        {
            ValidIssuer = issuer,
            ValidAudience = deploymentId,
            ValidTypes = [AttestationType],
            ValidAlgorithms = [SecurityAlgorithms.RsaSha256, SecurityAlgorithms.EcdsaSha256],
            IssuerSigningKeys = keys,
            RequireExpirationTime = true,
            RequireSignedTokens = true,
            ClockSkew = FederationProtocol.ClockSkew,
            LifetimeValidator = (notBefore, expires, _, _) =>
            {
                var now = timeProvider.GetUtcNow().UtcDateTime;
                return expires is not null
                    && now <= expires.Value + FederationProtocol.ClockSkew
                    && (notBefore is null || now + FederationProtocol.ClockSkew >= notBefore.Value);
            },
        });

        if (!result.IsValid)
        {
            return (null, result.Exception?.GetType().Name ?? "invalid");
        }

        var token = (JsonWebToken)result.SecurityToken;
        if (token.Id != tokenId)
        {
            return (null, "attestation is about another request");
        }

        return token.TryGetPayloadValue<JsonElement>(BodyClaim, out var body) ? (body, null) : (null, "attestation has no body");
    }
}
