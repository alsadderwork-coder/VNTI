namespace Vnti.Contracts.Credentials;

/// <summary>Identifiers from the specifications this library implements (verified 14 December 2026, ADR-026).</summary>
public static class CredentialProtocol
{
    /// <summary>SD-JWT VC media type and JOSE typ (draft-ietf-oauth-sd-jwt-vc, RFC Editor queue).</summary>
    public const string SdJwtVcType = "dc+sd-jwt";

    /// <summary>OpenID4VCI 1.0 credential format identifier for SD-JWT VC.</summary>
    public const string SdJwtVcFormat = "dc+sd-jwt";

    /// <summary>Key Binding JWT typ (RFC 9901 section 4.3).</summary>
    public const string KeyBindingType = "kb+jwt";

    /// <summary>OpenID4VCI 1.0 key proof typ for the jwt proof type.</summary>
    public const string ProofType = "openid4vci-proof+jwt";

    /// <summary>Status List Token typ and media type (draft-ietf-oauth-status-list, RFC Editor queue).</summary>
    public const string StatusListType = "statuslist+jwt";
    public const string StatusListMediaType = "application/statuslist+jwt";

    public const string PreAuthorizedCodeGrant = "urn:ietf:params:oauth:grant-type:pre-authorized_code";
    public const string CredentialOfferScheme = "openid-credential-offer://";

    /// <summary>VNTI's credential type for a destination authorisation, shared by every destination so wallets and verifiers need one profile.</summary>
    public const string AuthorisationVct = "urn:vnti:credential:destination-authorisation:1";

    /// <summary>Digest algorithm for disclosures and sd_hash (RFC 9901 default).</summary>
    public const string DigestAlgorithm = "sha-256";
}

/// <summary>A credential or proof failed a check. Code is the protocol error code where one exists.</summary>
public sealed class CredentialException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}
