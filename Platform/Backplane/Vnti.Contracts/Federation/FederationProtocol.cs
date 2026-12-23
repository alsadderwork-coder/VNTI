namespace Vnti.Contracts.Federation;

/// <summary>Constants of federation protocol v1.</summary>
public static class FederationProtocol
{
    public const int Version = 1;
    public const string EnvelopeType = "vnti-fed+jwt";
    public const string TrustEntryType = "vnti-trust+jwt";
    public const string TrustRevocationType = "vnti-trust-revocation+jwt";
    public const string OperatorAuthority = "operator";

    /// <summary>Envelopes are short-lived; the replay cache only has to remember them this long.</summary>
    public static readonly TimeSpan MaxEnvelopeLifetime = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan ClockSkew = TimeSpan.FromSeconds(30);

    /// <summary>
    /// The largest signed envelope accepted (ADR-040): the server's request limit. Documents of 10 MB in one application
    /// are base64-encoded twice, once in the package and once by the signature format, so they arrive as about 18 MB.
    /// </summary>
    public const int MaxEnvelopeBytes = 30_000_000;

    public static string NodeDeploymentId(string countryCode) => $"node:{countryCode.ToUpperInvariant()}";

    /// <summary>A country's traveller service (ADR-031): accounts and profiles of its nationals, and of non-member nationals vetted there.</summary>
    public static string HomeDeploymentId(string countryCode) => $"home:{countryCode.ToUpperInvariant()}";

    /// <summary>The operator's platform fee schedule for one country (ADR-032 A4), signed by the operator root.</summary>
    public const string PlatformFeeType = "vnti-platform-fee+jwt";

    /// <summary>A deployment's published member list (ADR-032 B1).</summary>
    public const string MemberListType = "vnti-members+jwt";
    public static readonly TimeSpan MemberListLifetime = TimeSpan.FromMinutes(10);

    internal static class Claims
    {
        public const string MessageType = "vnti_msg";
        public const string ProtocolVersion = "vnti_ver";
        public const string CorrelationId = "vnti_corr";
        public const string Purpose = "vnti_purpose";
        public const string Payload = "vnti_payload";
        public const string Authority = "vnti_authority";
        public const string DeploymentId = "vnti_deployment";
        public const string Country = "vnti_country";
        public const string Keys = "vnti_keys";
        public const string RevokedKeyIds = "vnti_revoked_kids";
        public const string Entries = "vnti_entries";
        public const string Revocations = "vnti_revocations";
    }
}
