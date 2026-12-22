using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Vnti.Core.Services.Operator;

/// <summary>
/// ADR-073: how a node and the operator payment service authenticate each other. Each country shares one secret with
/// the operator (the node's Payments:WebhookSecret). A request carries X-Vnti-Country and X-Vnti-Signature
/// "t=&lt;unix seconds&gt;,v1=&lt;hex HMAC-SHA256 of 't.METHOD path?query.body'&gt;"; the operator signs the webhooks it forwards to
/// the node with the node's own webhook scheme (HMAC of 't.body'), so the node's check is unchanged.
/// </summary>
public static class OperatorWire
{
    public const string CountryHeader = "X-Vnti-Country";
    public const string SignatureHeader = "X-Vnti-Signature";
    public static readonly TimeSpan Tolerance = TimeSpan.FromMinutes(5);

    public static string Canonical(string timestamp, string method, string pathAndQuery, string body) =>
        $"{timestamp}.{method.ToUpperInvariant()} {pathAndQuery}.{body}";

    public static string Hmac(string secret, string text) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(text)));

    public static string Header(string secret, DateTimeOffset now, string method, string pathAndQuery, string body)
    {
        var timestamp = now.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        return $"t={timestamp},v1={Hmac(secret, Canonical(timestamp, method, pathAndQuery, body))}";
    }

    /// <summary>The node's webhook signature (the payment provider scheme it already checks).</summary>
    public static string WebhookHeader(string secret, DateTimeOffset now, string body)
    {
        var timestamp = now.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        return $"t={timestamp},v1={Hmac(secret, $"{timestamp}.{body}")}";
    }

    public static bool Verify(string? header, string secret, DateTimeOffset now, string method, string pathAndQuery, string body) =>
        Check(header, secret, now, t => Canonical(t, method, pathAndQuery, body));

    public static bool VerifyWebhook(string? header, string secret, DateTimeOffset now, string body) =>
        Check(header, secret, now, t => $"{t}.{body}");

    private static bool Check(string? header, string secret, DateTimeOffset now, Func<string, string> text)
    {
        if (string.IsNullOrEmpty(header) || string.IsNullOrEmpty(secret))
        {
            return false;
        }

        var parts = header.Split(',').Select(p => p.Split('=', 2)).Where(p => p.Length == 2).ToDictionary(p => p[0].Trim(), p => p[1].Trim(), StringComparer.Ordinal);
        if (!parts.TryGetValue("t", out var timestamp) || !parts.TryGetValue("v1", out var signature)
            || !long.TryParse(timestamp, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
            || (now - DateTimeOffset.FromUnixTimeSeconds(seconds)).Duration() > Tolerance)
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Hmac(secret, text(timestamp))), Encoding.ASCII.GetBytes(signature));
    }
}

/// <summary>Node to operator: open a checkout for one payment order.</summary>
public sealed record OperatorCheckoutRequest(Guid OrderId, decimal Amount, string Currency, string Description, string ReturnUrl, string WebhookUrl, IReadOnlyList<Providers.CheckoutLine> Lines, string? Reference);

public sealed record OperatorCheckoutResponse(string CheckoutId, string CheckoutUrl);

public sealed record OperatorRefundRequest(string CheckoutId, decimal Amount, string Currency, string IdempotencyKey);

public sealed record OperatorRefundResponse(string Reference);

/// <summary>ADR-073: who collects this country's fees: its own merchant (country) or the platform operator (operator).</summary>
public sealed record FeeCollectionMode(string Mode)
{
    public const string Country = "country";
    public const string Operator = "operator";

    public static bool IsKnown(string? mode) => mode is Country or Operator;

    public bool ByOperator => Mode == Operator;
}
