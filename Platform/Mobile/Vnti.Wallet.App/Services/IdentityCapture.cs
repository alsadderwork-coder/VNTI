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
    public string? Unavailable => L.T("app.face.androidOnly");

    public Task<string?> CaptureAsync(IdentityCaptureView session, CancellationToken ct) => throw new IdentityCaptureException(Unavailable!);
}

/// <summary>
/// The passport chip's photo (DG2), kept encrypted on this phone after a successful verification so a trip clearance can
/// compare a new selfie with it without reading the chip again. Removed at sign-out and when the passport changes.
/// </summary>
internal static class ChipPortrait
{
    private const string Key = "vnti.chip-portrait";

    public static Task KeepAsync(byte[] dg2) => SecureStorage.Default.SetAsync(Key, Convert.ToBase64String(dg2));

    /// <summary>DG2, base64.</summary>
    public static Task<string?> RecallAsync() => SecureStorage.Default.GetAsync(Key);

    public static void Forget() => SecureStorage.Default.Remove(Key);
}

/// <summary>
/// The two printed lines of a passport without a chip, as this phone read them from the picture (ADR-079). They go with the
/// identity check, where the home service checks them again. Kept encrypted between the steps of the application.
/// </summary>
internal static class PrintedMrz
{
    private const string Key = "vnti.printed-mrz";

    /// <summary>Where earlier versions of the app kept the passport number; the profile has it now.</summary>
    private const string EarlierKey = "vnti.chip-key";

    public static Task KeepAsync(string lines) => SecureStorage.Default.SetAsync(Key, lines);

    public static Task<string?> RecallAsync() => SecureStorage.Default.GetAsync(Key);

    public static void Forget()
    {
        SecureStorage.Default.Remove(Key);
        SecureStorage.Default.Remove(EarlierKey);
    }
}
