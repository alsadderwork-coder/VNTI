namespace Vnti.Api.Common.Federation;

/// <summary>Bound from the "Federation" section: this deployment's signing key, the trust bundle and peer addresses.</summary>
public sealed class FederationOptions
{
    public const string Section = "Federation";

    public string SigningKeyPemPath { get; set; } = string.Empty;
    public string TrustBundlePath { get; set; } = string.Empty;

    /// <summary>Deployment id ("hub", "node:SA") to base URL.</summary>
    public Dictionary<string, string> Peers { get; set; } = new(StringComparer.Ordinal);

    public int RelayPollMilliseconds { get; set; } = 1000;
}
