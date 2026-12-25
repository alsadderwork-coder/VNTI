using System.Diagnostics.CodeAnalysis;

namespace Vnti.Core.Services.Providers;

/// <summary>
/// ADR-075: the reference of a live face capture made with a real provider's SDK in the traveller app:
/// <c>rgl1.&lt;liveness transaction&gt;.&lt;tag&gt;</c>. The transaction names the provider's own record of the capture and the
/// tag is the one-time value the home service issued for it. It carries no image and no verdict: the country's Business
/// host asks the provider's server for the outcome. Any other token is a simulated capture.
/// </summary>
public sealed record FaceCaptureToken(string TransactionId, string Tag)
{
    public const string Prefix = "rgl1.";

    /// <summary>The provider id of Regula Face SDK, in registrations, evidence and the Business call.</summary>
    public const string RegulaProvider = "regula-face";

    /// <summary>
    /// Letters, digits, hyphens and underscores. Regula documents 127 characters, but Face API 8.5 stores the tag in a
    /// column of 36 and refuses to start the session of a longer one.
    /// </summary>
    public const int MaxTagLength = 36;

    private const int MaxTransactionLength = 64;

    public static bool IsCapture(string? token) => token is not null && token.StartsWith(Prefix, StringComparison.Ordinal);

    public static bool TryParse(string? token, [NotNullWhen(true)] out FaceCaptureToken? capture)
    {
        capture = null;
        if (!IsCapture(token))
        {
            return false;
        }

        var parts = token![Prefix.Length..].Split('.');
        if (parts.Length != 2 || !Valid(parts[0], MaxTransactionLength) || !Valid(parts[1], MaxTagLength))
        {
            return false;
        }

        capture = new(parts[0], parts[1]);
        return true;
    }

    public override string ToString() => $"{Prefix}{TransactionId}.{Tag}";

    private static bool Valid(string value, int max) =>
        value.Length > 0 && value.Length <= max && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
}
