namespace Vnti.Federation;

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

    public static string NodeDeploymentId(string countryCode) => $"node:{countryCode.ToUpperInvariant()}";

    /// <summary>A country's traveller service (ADR-031): accounts and profiles of its nationals, and of non-member nationals vetted there.</summary>
    public static string HomeDeploymentId(string countryCode) => $"home:{countryCode.ToUpperInvariant()}";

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
    }
}
