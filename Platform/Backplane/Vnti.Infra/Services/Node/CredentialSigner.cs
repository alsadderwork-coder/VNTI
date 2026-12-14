using System.Text.Json.Nodes;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Vnti.Core.Domain.Authorisations;
using Vnti.Credentials;
using Vnti.Infra.Security.Tokens;

namespace Vnti.Infra.Services.Node;

/// <summary>
/// Signs the node's credentials with its credential key, separate from its access-token key (ADR-009).
/// Two forms: the compact JWS the traveller portal shows and the verification API checks, and the
/// SD-JWT VC issued to wallets over OpenID4VCI with its Token Status List (ADR-026).
/// </summary>
public sealed class CredentialSigner(SigningKeyRing keyRing, string issuer, string credentialIssuer)
{
    public const string CredentialType = "vnti-authz+jwt";
    public const string CredentialConfigurationId = "vnti_destination_authorisation";
    public const string StatusListPath = "/statuslists/1";
    public const int StatusBits = 2;

    private readonly JsonWebTokenHandler _handler = new() { SetDefaultTimesOnTokenCreation = false };

    public SigningKeyRing Keys => keyRing;

    /// <summary>The OpenID4VCI credential issuer identifier and SD-JWT VC iss: the node's public base URL.</summary>
    public string CredentialIssuer => credentialIssuer;

    public string StatusListUri => credentialIssuer + StatusListPath;

    private SigningCredentials Credentials => new(keyRing.ActiveKey, SecurityAlgorithms.RsaSha256);

    public string Sign(Authorisation authorisation, string documentNumber, string holderName, DateTimeOffset now) =>
        _handler.CreateToken(new SecurityTokenDescriptor
        {
            TokenType = CredentialType,
            Issuer = issuer,
            IssuedAt = now.UtcDateTime,
            NotBefore = authorisation.ValidFrom.UtcDateTime,
            Expires = authorisation.ValidUntil.UtcDateTime,
            SigningCredentials = Credentials,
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

    /// <summary>
    /// SD-JWT VC bound to the wallet's key. Destination, product and validity are always visible; the
    /// authorisation number, names and document are selectively disclosable so a verifier receives only
    /// its registered claim set (FR-CRE-011). No pairwise subject id goes into the wallet credential.
    /// </summary>
    public string SignSdJwtVc(Authorisation authorisation, string documentNumber, string givenNames, string surname, JsonObject holderJwk, DateTimeOffset now)
    {
        var visible = new JsonObject
        {
            ["iss"] = credentialIssuer,
            ["iat"] = now.ToUnixTimeSeconds(),
            ["nbf"] = authorisation.ValidFrom.ToUnixTimeSeconds(),
            ["exp"] = authorisation.ValidUntil.ToUnixTimeSeconds(),
            ["vct"] = CredentialProtocol.AuthorisationVct,
            ["cnf"] = new JsonObject { ["jwk"] = holderJwk.DeepClone() },
            ["status"] = new JsonObject { ["status_list"] = new JsonObject { ["idx"] = authorisation.StatusListIndex ?? throw new InvalidOperationException("No status index."), ["uri"] = StatusListUri } },
            ["destination"] = authorisation.CountryCode,
            ["product"] = authorisation.ProductCode,
        };
        var selective = new Dictionary<string, JsonNode?>
        {
            ["authorisation_number"] = authorisation.AuthorisationNumber,
            ["given_name"] = givenNames,
            ["family_name"] = surname,
            ["document_number"] = documentNumber,
            ["document_issuing_country"] = authorisation.DocumentIssuingCountry,
        };
        return SdJwt.Issue(visible, selective, Credentials, CredentialProtocol.SdJwtVcType);
    }

    /// <summary>Status List Token: refresh after ttl, usable offline until exp (FR-CRE-009).</summary>
    public string SignStatusList(IReadOnlyList<byte> statuses, DateTimeOffset now, TimeSpan lifetime, TimeSpan timeToLive) =>
        StatusListToken.Create(StatusListUri, statuses, StatusBits, now, lifetime, timeToLive, Credentials);
}
