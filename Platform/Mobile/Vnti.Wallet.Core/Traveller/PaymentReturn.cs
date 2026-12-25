namespace Vnti.Wallet.Core.Traveller;

/// <summary>
/// Recognises the end of a payment on the provider's page. The provider sends the traveller to the home portal's address
/// (the country's payment return setting), with the paid checkout in <c>paid</c>; the app takes that as the way back.
/// </summary>
public static class PaymentReturn
{
    public static bool IsBack(Uri address, string checkoutUrl, string? portalUrl)
    {
        ArgumentNullException.ThrowIfNull(address);
        var checkout = new Uri(checkoutUrl);
        if (SameOrigin(address, checkout))
        {
            return false;
        }

        return Paid(address) is not null || (Uri.TryCreate(portalUrl, UriKind.Absolute, out var portal) && SameOrigin(address, portal));
    }

    /// <summary>The checkout the provider says was paid; only the country's own status proves it.</summary>
    public static string? Paid(Uri address)
    {
        ArgumentNullException.ThrowIfNull(address);
        var value = address.Query.TrimStart('?').Split('&').Select(p => p.Split('=', 2)).FirstOrDefault(p => p is ["paid", { Length: > 0 }])?[1];
        return value is null ? null : Uri.UnescapeDataString(value);
    }

    private static bool SameOrigin(Uri a, Uri b) => Uri.Compare(a, b, UriComponents.SchemeAndServer, UriFormat.Unescaped, StringComparison.OrdinalIgnoreCase) == 0;
}
