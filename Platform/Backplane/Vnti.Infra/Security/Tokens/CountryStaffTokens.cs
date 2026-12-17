using System.Security.Claims;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Vnti.Core.Services.Security;

namespace Vnti.Infra.Security.Tokens;

/// <summary>The same country's node as the issuer of staff tokens a home service accepts (ADR-052).</summary>
/// <param name="Issuer">The node's Deployment:Issuer.</param>
/// <param name="Audience">The node's Deployment:Audience.</param>
/// <param name="JwksUrl">The node's /.well-known/jwks.json, reached inside the country's network.</param>
public sealed record CountryStaffTokenOptions(string Issuer, string Audience, Uri JwksUrl)
{
    public const string Section = "Home:CountryStaff";
}

/// <summary>
/// ADR-052: lets the home service accept sign-ins of its own country's staff accounts, which live at the node. A token
/// is accepted only when it is the node's (issuer, audience, RS256 key from the node's JWKS), names this country and
/// is a staff token; its permissions are then replaced by the home permissions they map to
/// (<see cref="CountryStaffPermissions"/>), so nothing else the token carries counts here.
/// </summary>
public sealed class CountryStaffTokens(CountryStaffTokenOptions options, string country, HttpClient http, TimeProvider timeProvider)
{
    /// <summary>Authentication scheme name.</summary>
    public const string Scheme = "CountryStaff";

    /// <summary>The role of the mapped principal at the home service.</summary>
    public const string Role = "country-staff";

    private static readonly TimeSpan Refresh = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan MissRetry = TimeSpan.FromSeconds(30);
    private readonly Lock _gate = new();
    private IReadOnlyList<SecurityKey> _keys = [];
    private DateTimeOffset _fetchedAt = DateTimeOffset.MinValue;

    public string Issuer => options.Issuer;

    /// <summary>True when the token, read without validation, names the node as its issuer.</summary>
    public bool IsCountryStaffToken(string token)
    {
        try
        {
            return new JsonWebToken(token).Issuer == options.Issuer;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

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
        IssuerSigningKeyResolver = (_, _, kid, _) => KeysFor(kid),
        NameClaimType = JwtRegisteredClaimNames.Sub,
        RoleClaimType = VntiClaims.Role,
    };

    /// <summary>
    /// The home principal for a validated node token, or null with the reason when the token names another country or
    /// is not a staff token.
    /// </summary>
    public (ClaimsPrincipal? Principal, string? Problem) Map(ClaimsPrincipal validated)
    {
        var subject = validated.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
        if (string.IsNullOrEmpty(subject))
        {
            return (null, "token without subject");
        }

        var tokenCountry = validated.FindFirst(VntiClaims.Country)?.Value;
        if (!string.Equals(tokenCountry, country, StringComparison.OrdinalIgnoreCase))
        {
            return (null, $"token country '{tokenCountry}' is not this home service's country");
        }

        var role = validated.FindFirst(VntiClaims.Role)?.Value;
        if (role is null || role == Roles.Integration || role == Roles.Traveller || role == Roles.Verifier)
        {
            return (null, $"role '{role}' is not a staff role");
        }

        var identity = new ClaimsIdentity(Scheme, JwtRegisteredClaimNames.Sub, VntiClaims.Role);
        identity.AddClaim(new Claim(JwtRegisteredClaimNames.Sub, subject));
        identity.AddClaim(new Claim(VntiClaims.Role, Role));
        identity.AddClaim(new Claim(VntiClaims.Country, country));
        foreach (var permission in CountryStaffPermissions.Map(validated.FindAll(VntiClaims.Permission).Select(c => c.Value)))
        {
            identity.AddClaim(new Claim(VntiClaims.Permission, permission));
        }

        return (new ClaimsPrincipal(identity), null);
    }

    private IEnumerable<SecurityKey> KeysFor(string? kid)
    {
        var keys = _keys;
        var now = timeProvider.GetUtcNow();
        var known = keys.Any(k => k.KeyId == kid);
        if (now - _fetchedAt > Refresh || (!known && now - _fetchedAt > MissRetry))
        {
            lock (_gate)
            {
                if (now - _fetchedAt > Refresh || (!_keys.Any(k => k.KeyId == kid) && now - _fetchedAt > MissRetry))
                {
                    _fetchedAt = now;
                    try
                    {
                        // The resolver is synchronous; this runs at most once per 30 seconds and only inside the country's network.
                        var json = http.GetStringAsync(options.JwksUrl).GetAwaiter().GetResult();
                        _keys = new JsonWebKeySet(json).GetSigningKeys().ToList();
                    }
                    catch (Exception e) when (e is HttpRequestException or TaskCanceledException or ArgumentException)
                    {
                        // Keep the keys already known; the token fails validation if its key is not among them.
                    }
                }

                keys = _keys;
            }
        }

        return keys.Where(k => k.KeyId == kid);
    }
}
