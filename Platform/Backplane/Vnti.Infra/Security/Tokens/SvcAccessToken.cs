using System.Security.Claims;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Vnti.Core.Services.Security;

namespace Vnti.Infra.Security.Tokens;

public sealed record TokenIssuerOptions(string Issuer, string Audience, TimeSpan AccessTokenLifetime)
{
    public static readonly TimeSpan ClockSkew = TimeSpan.FromSeconds(30);
}

/// <summary>
/// Issues and validates the access tokens of one deployment (ADR-020): issuing and validation, JWKS
/// and rotation. Sign-in, refresh rotation and lockout live in SvcAccountAuth.
/// </summary>
public sealed class SvcAccessToken(SigningKeyRing keyRing, TokenIssuerOptions options, TimeProvider timeProvider)
{
    private readonly JsonWebTokenHandler _handler = new() { SetDefaultTimesOnTokenCreation = false };

    public TimeSpan Lifetime => options.AccessTokenLifetime;

    public string Issue(string subjectId, string? countryCode, string? role, IEnumerable<string> permissions, IReadOnlyDictionary<string, object>? extraClaims = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(subjectId);
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var claims = new Dictionary<string, object>
        {
            [JwtRegisteredClaimNames.Sub] = subjectId,
            [JwtRegisteredClaimNames.Jti] = Guid.NewGuid().ToString("N"),
            [VntiClaims.Permission] = permissions.ToArray(),
        };
        if (countryCode is not null)
        {
            claims[VntiClaims.Country] = countryCode;
        }

        if (role is not null)
        {
            claims[VntiClaims.Role] = role;
        }

        foreach (var (name, value) in extraClaims ?? new Dictionary<string, object>())
        {
            claims.TryAdd(name, value);
        }

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = options.Issuer,
            Audience = options.Audience,
            IssuedAt = now,
            NotBefore = now,
            Expires = now + options.AccessTokenLifetime,
            Claims = claims,
            TokenType = "at+jwt",
            SigningCredentials = new SigningCredentials(keyRing.ActiveKey, SecurityAlgorithms.RsaSha256),
        };
        return _handler.CreateToken(descriptor);
    }

    public JwksDocument GetJwks() => JwksDocument.From(keyRing.VerificationKeys);

    /// <summary>Validation rules shared by the API hosts and tests: own issuer, own audience, own keys, RS256 only.</summary>
    public TokenValidationParameters CreateValidationParameters() => new()
    {
        ValidIssuer = options.Issuer,
        ValidAudience = options.Audience,
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateLifetime = true,
        RequireExpirationTime = true,
        RequireSignedTokens = true,
        ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
        ValidTypes = ["at+jwt"],
        ClockSkew = TokenIssuerOptions.ClockSkew,
        IssuerSigningKeyResolver = (_, _, kid, _) => keyRing.VerificationKeys.Where(k => k.KeyId == kid),
        LifetimeValidator = (notBefore, expires, _, parameters) =>
        {
            var now = timeProvider.GetUtcNow().UtcDateTime;
            return expires is not null
                && now <= expires.Value + parameters.ClockSkew
                && (notBefore is null || now + parameters.ClockSkew >= notBefore.Value);
        },
        NameClaimType = JwtRegisteredClaimNames.Sub,
        RoleClaimType = VntiClaims.Role,
    };

    public async Task<ClaimsIdentity?> ValidateAsync(string token)
    {
        var result = await _handler.ValidateTokenAsync(token, CreateValidationParameters());
        return result.IsValid ? result.ClaimsIdentity : null;
    }
}
