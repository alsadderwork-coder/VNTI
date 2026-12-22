namespace Vnti.Wallet.App.Services;

/// <summary>One live face capture opened by the home service (ADR-075): which provider, where, and the one-time tag to bind it to.</summary>
public sealed record IdentityCaptureView(string Provider, string ServiceUrl, string Tag, DateTimeOffset ExpiresAt)
{
    public const string Regula = "regula-face";
}

/// <summary>Why a capture did not finish, in words for the traveller.</summary>
public sealed class IdentityCaptureException(string message) : Exception(message);

/// <summary>
/// The live face check with the home country's identity provider (ADR-075). There is no simulated capture in the app: on
/// a platform without the provider's SDK the check is unavailable.
/// </summary>
public interface IIdentityCapture
{
    /// <summary>Null when the check can run on this device; otherwise why not.</summary>
    string? Unavailable { get; }

    /// <summary>
    /// Runs the provider's camera screen and returns the reference the home service verifies with the provider, or null
    /// when the traveller cancelled. Throws <see cref="IdentityCaptureException"/> when the check did not pass.
    /// </summary>
    Task<string?> CaptureAsync(IdentityCaptureView session, CancellationToken ct);
}

/// <summary>Off Android: no provider SDK is integrated yet.</summary>
public sealed class UnsupportedIdentityCapture : IIdentityCapture
{
    public string? Unavailable => "The face check needs the Android app.";

    public Task<string?> CaptureAsync(IdentityCaptureView session, CancellationToken ct) => throw new IdentityCaptureException(Unavailable!);
}

/// <summary>
/// The passport chip's photo (DG2), kept encrypted on this phone after a successful verification so a trip clearance can
/// compare a new selfie with it without reading the chip again. The home service does not keep it. Removed at sign-out
/// and when another passport is added.
/// </summary>
internal static class ChipPortrait
{
    private const string Key = "vnti.chip-portrait";

    public static Task KeepAsync(byte[] dg2) => SecureStorage.Default.SetAsync(Key, Convert.ToBase64String(dg2));

    /// <summary>DG2, base64.</summary>
    public static Task<string?> RecallAsync() => SecureStorage.Default.GetAsync(Key);

    public static void Forget() => SecureStorage.Default.Remove(Key);
}
