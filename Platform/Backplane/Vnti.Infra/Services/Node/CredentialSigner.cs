using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Vnti.Core.Domain.Authorisations;
using Vnti.Infra.Security.Tokens;

namespace Vnti.Infra.Services.Node;

/// <summary>
/// Signs the authorisation credential with the node's credential key, separate from its access-token
/// key (ADR-009 direction). Pilot format: a JWS the traveller can show and a verifier can check
/// against the node's credential JWKS. Wallet formats (SD-JWT VC, mdoc) are out of the pilot scope.
/// </summary>
public sealed class CredentialSigner(SigningKeyRing keyRing, string issuer)
{
    public const string CredentialType = "vnti-authz+jwt";
    private readonly JsonWebTokenHandler _handler = new() { SetDefaultTimesOnTokenCreation = false };

    public SigningKeyRing Keys => keyRing;

    public string Sign(Authorisation authorisation, string documentNumber, string holderName, DateTimeOffset now) =>
        _handler.CreateToken(new SecurityTokenDescriptor
        {
            TokenType = CredentialType,
            Issuer = issuer,
            IssuedAt = now.UtcDateTime,
            NotBefore = authorisation.ValidFrom.UtcDateTime,
            Expires = authorisation.ValidUntil.UtcDateTime,
            SigningCredentials = new SigningCredentials(keyRing.ActiveKey, SecurityAlgorithms.RsaSha256),
            Claims = new Dictionary<string, object>
            {
                [JwtRegisteredClaimNames.Sub] = authorisation.SubjectId,
                [JwtRegisteredClaimNames.Jti] = authorisation.Id.ToString("N"),
                ["vnti_authz"] = new Dictionary<string, object>
                {
                    ["number"] = authorisation.AuthorisationNumber,
                    ["destination"] = authorisation.CountryCode,
                    ["product"] = authorisation.ProductCode,
                    ["holder"] = holderName,
                    ["document"] = new Dictionary<string, object>
                    {
                        ["issuingCountry"] = authorisation.DocumentIssuingCountry,
                        ["number"] = documentNumber,
                    },
                },
            },
        });
}
