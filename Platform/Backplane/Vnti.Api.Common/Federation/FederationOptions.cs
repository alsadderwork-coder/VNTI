namespace Vnti.Api.Common.Federation;

/// <summary>Bound from the "Federation" section: this deployment's signing key, the trust bundle and peer addresses.</summary>
public sealed class FederationOptions
{
    public const string Section = "Federation";

    public string SigningKeyPemPath { get; set; } = string.Empty;
    public string TrustBundlePath { get; set; } = string.Empty;

    /// <summary>
    /// National Node only (ADR-037): PKCS#8 PEM of the P-256 key for sealed destination answers. Its public half must be in
    /// the node's trust entry with use "enc". Empty: the node refuses sealed answers.
    /// </summary>
    public string AnswerKeyPemPath { get; set; } = string.Empty;

    /// <summary>
    /// Optional file in trust bundle format whose roots this deployment pins (entries in it are ignored).
    /// When set, the roots in the distributed bundle are ignored. Production sets it: each deployment's owner
    /// pins the roots it accepted out of band, so the bundle publisher cannot substitute a root.
    /// </summary>
    public string PinnedRootsPath { get; set; } = string.Empty;

    /// <summary>How often the trust bundle file is checked for changes (rotation, revocation). 0 turns reloading off.</summary>
    public int TrustBundleReloadSeconds { get; set; } = 60;

    /// <summary>Deployment id ("home:JM", "node:JM") to base URL.</summary>
    public Dictionary<string, string> Peers { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// How often the member lists of the peers are pulled and verified (ADR-032 B3). 0 turns it off. Entries are loaded
    /// only when their country's root is pinned here, so a peer cannot add a member this deployment has not accepted.
    /// </summary>
    public int MemberListSyncSeconds { get; set; } = 300;

    public int RelayPollMilliseconds { get; set; } = 1000;

    /// <summary>Optional mutual TLS between deployments, on top of the signed envelopes (defence in depth).</summary>
    public FederationMtlsOptions Mtls { get; set; } = new();
}

/// <summary>
/// Federation mTLS. Outbound: a client certificate (PEM) is presented to peers. Inbound: when Required, the
/// receive endpoint accepts a message only over a connection whose client certificate chains to the
/// federation CA bundle and whose subject common name is the sending deployment id ("home:JM", "node:JM").
/// Inbound needs TLS terminated by this process (Kestrel); behind an ingress or mesh that terminates TLS,
/// enforce mTLS there instead and leave Required off.
/// </summary>
public sealed class FederationMtlsOptions
{
    public string ClientCertificatePath { get; set; } = string.Empty;
    public string ClientKeyPath { get; set; } = string.Empty;
    public string CaBundlePath { get; set; } = string.Empty;
    public bool Required { get; set; }
}
