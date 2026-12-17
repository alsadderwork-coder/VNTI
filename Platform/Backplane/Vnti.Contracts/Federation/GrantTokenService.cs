using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Vnti.Contracts.Federation;

/// <summary>What a verified grant token says: which client it was issued to and for which member country.</summary>
public sealed record GrantToken(string ClientId, string MemberCountry, DateTimeOffset ExpiresAt);

/// <summary>
/// The short-lived token a country's node gives another member after checking its client credentials and TOTP code
/// (ADR-047). Signed with the node's federation key and addressed to the issuing country only, so both the node and the
/// country's traveller service can verify it through the trust registry. It proves the credentials were checked; what the
/// member may do is always read from the stored grant. Its type keeps it from being used as an envelope or attestation.
/// </summary>
public sealed class GrantTokenService(string deploymentId, SigningCredentials credentials, TrustRegistry registry, TimeProvider timeProvider)
{
    public const string TokenType = "vnti-grant+jwt";
    private const string MemberClaim = "vnti_member";
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

    private readonly JsonWebTokenHandler _handler = new() { SetDefaultTimesOnTokenCreation = false };
    private readonly string _country = deploymentId[(deploymentId.IndexOf(':', StringComparison.Ordinal) + 1)..].ToUpperInvariant();

    private string Issuer => FederationProtocol.NodeDeploymentId(_country);

    private string Audience => $"country:{_country}";

    public string Issue(string clientId, string memberCountry)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(clientId);
        ArgumentException.ThrowIfNullOrWhiteSpace(memberCountry);
        if (deploymentId != Issuer)
        {
            throw new InvalidOperationException("Only a country's node issues grant tokens.");
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        return _handler.CreateToken(new SecurityTokenDescriptor
        {
            TokenType = TokenType,
            Issuer = Issuer,
            Audience = Audience,
            IssuedAt = now,
            NotBefore = now,
            Expires = now + Lifetime,
            SigningCredentials = credentials,
            Claims = new Dictionary<string, object>
            {
                [JwtRegisteredClaimNames.Jti] = Guid.CreateVersion7().ToString("N"),
                [JwtRegisteredClaimNames.Sub] = clientId,
                [MemberClaim] = memberCountry.ToUpperInvariant(),
            },
        });
    }

    /// <summary>Returns the token's content when this country's node issued it and it is still valid, otherwise the reason.</summary>
    public async Task<(GrantToken? Token, string? Problem)> VerifyAsync(string token)
    {
        var keys = registry.KeysFor(Issuer);
        if (keys.Count == 0)
        {
            return (null, $"no trusted keys for '{Issuer}'");
        }

        var result = await _handler.ValidateTokenAsync(token, new TokenValidationParameters
        {
            ValidIssuer = Issuer,
            ValidAudience = Audience,
            ValidTypes = [TokenType],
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
            return (null, result.Exception is SecurityTokenInvalidLifetimeException or SecurityTokenExpiredException ? "the grant token has expired" : "the grant token is not valid");
        }

        var jwt = (JsonWebToken)result.SecurityToken;
        return jwt.TryGetPayloadValue<string>(MemberClaim, out var member) && !string.IsNullOrEmpty(jwt.Subject)
            ? (new GrantToken(jwt.Subject, member, new DateTimeOffset(jwt.ValidTo, TimeSpan.Zero)), null)
            : (null, "the grant token names no member country");
    }
}
