using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Vnti.Contracts.Credentials;
using Vnti.Core.Domain.Entities;
using Vnti.Infra.EventHandlers;
using Vnti.Infra.Security.Tokens;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Assessments;
using Vnti.Infra.Services.Authorisations;
using Vnti.Infra.Services.Catalogue;
using Vnti.Infra.Services.Exchange;
using Vnti.Infra.Services.Integrations;
using Vnti.Infra.Services.Movement;
using Vnti.Infra.Services.Notifications;
using Vnti.Infra.Services.Payments;
using Vnti.Infra.Services.Reporting;
using Vnti.Infra.Services.Scheduling;
using Vnti.Infra.Services.Trips;
using Vnti.Infra.Settings;

namespace Vnti.Infra.Services.Wallet;

/// <summary>
/// Signs the node's credentials with its credential keys, separate from its access-token key (ADR-009).
/// Two forms: the compact JWS the traveller portal shows and the verification API checks (RS256, the
/// credential key ring), and the SD-JWT VC issued to wallets over OpenID4VCI with its Token Status List
/// (ES256 with the country CA chain in x5c, ADR-027; RS256 before it).
/// </summary>
public sealed class CredentialSigner(SigningKeyRing keyRing, IssuerCertificate issuerCertificate, string issuer, string credentialIssuer)
{
    public const string CredentialType = "vnti-authz+jwt";
    public const string CredentialConfigurationId = "vnti_destination_authorisation";
    public const string StatusListPath = "/statuslists/1";
    public const int StatusBits = 2;

    private readonly JsonWebTokenHandler _handler = new() { SetDefaultTimesOnTokenCreation = false };

    public SigningKeyRing Keys => keyRing;

    /// <summary>The ES256 key and certificate chain for wallet credentials, the status list and OpenID4VP request objects.</summary>
    public IssuerCertificate Certificate => issuerCertificate;

    /// <summary>
    /// The credential JWKS: the ES256 key with its x5c chain (verifiers must still check the chain against the
    /// country's pinned CA), then the RSA keys of credentials issued before ADR-027.
    /// </summary>
    public JsonObject CredentialJwks()
    {
        var ec = issuerCertificate.Key.ExportParameters(false);
        var keys = new JsonArray(new JsonObject
        {
            ["kty"] = "EC",
            ["crv"] = "P-256",
            ["use"] = "sig",
            ["alg"] = SecurityAlgorithms.EcdsaSha256,
            ["kid"] = issuerCertificate.SecurityKey.KeyId,
            ["x"] = Base64UrlEncoder.Encode(ec.Q.X),
            ["y"] = Base64UrlEncoder.Encode(ec.Q.Y),
            ["x5c"] = new JsonArray(X509Trust.HeaderValue(issuerCertificate.Chain).Select(c => (JsonNode)c).ToArray()),
        });
        foreach (var rsa in JwksDocument.From(keyRing.VerificationKeys).Keys)
        {
            keys.Add(JsonSerializer.SerializeToNode(rsa));
        }

        return new JsonObject { ["keys"] = keys };
    }

    /// <summary>
    /// How this node trusts its own wallet credentials: its country's pinned credential CA (or the ephemeral
    /// CA in Testing), and the RSA keys of credentials issued before ADR-027.
    /// </summary>
    public IssuerTrust OwnTrust(IReadOnlyList<System.Security.Cryptography.X509Certificates.X509Certificate2> pinnedRoots) =>
        IssuerTrust.FromRoots(pinnedRoots.Count > 0 ? pinnedRoots : issuerCertificate.EphemeralAnchor is { } anchor ? [anchor] : [], keyRing.VerificationKeys);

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
                    ["fastTrack"] = authorisation.FastTrack,
                    ["visaEffect"] = authorisation.VisaEffect,
                    ["documentType"] = authorisation.DocumentType,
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
            ["fast_track"] = authorisation.FastTrack,
            ["visa_effect"] = authorisation.VisaEffect,
        };
        if (authorisation.NationalLinked)
        {
            // ADR-033 R2: the national ETA or eVisa record is the legal authorisation; the credential references it.
            visible["national_authorisation"] = "linked";
        }

        var selective = new Dictionary<string, JsonNode?>
        {
            ["authorisation_number"] = authorisation.AuthorisationNumber,
            ["given_name"] = givenNames,
            ["family_name"] = surname,
            ["document_number"] = documentNumber,
            ["document_issuing_country"] = authorisation.DocumentIssuingCountry,
            ["document_type"] = authorisation.DocumentType,
        };
        return SdJwt.Issue(visible, selective, issuerCertificate.Credentials, CredentialProtocol.SdJwtVcType, issuerCertificate.HeaderCopy());
    }

    /// <summary>Status List Token: refresh after ttl, usable offline until exp (FR-CRE-009).</summary>
    public string SignStatusList(IReadOnlyList<byte> statuses, DateTimeOffset now, TimeSpan lifetime, TimeSpan timeToLive) =>
        StatusListToken.Create(StatusListUri, statuses, StatusBits, now, lifetime, timeToLive, issuerCertificate.Credentials, issuerCertificate.HeaderCopy());
}
