namespace Vnti.Wallet.App;

/// <summary>
/// Where the app finds the platform (ADR-031): the traveller's own home country's traveller service. A national of a
/// non-member country picks the member country they visited last. Debug builds default to the local pilot stack through
/// the Android emulator's address for the development machine (10.0.2.2); a phone on the same network needs the
/// machine's LAN address, set on the app's settings screen. Release builds use each member's published address.
/// </summary>
public static class AppSettings
{
    private const string HomeCountryKey = "home_country";
    private const string HomeUrlKey = "home_url";

    /// <summary>The member countries the app offers, with their traveller service addresses for this build.</summary>
    public static IReadOnlyList<(string Country, string Name, Uri DefaultUrl)> Members { get; } =
    [
#if DEBUG
        ("JM", "Jamaica (synthetic pilot)", new Uri("http://10.0.2.2:5101")),
        ("TT", "Trinidad and Tobago (synthetic pilot)", new Uri("http://10.0.2.2:5102")),
        ("BB", "Barbados (synthetic pilot)", new Uri("http://10.0.2.2:5103")),
        ("JO", "Jordan (simulated member, ADR-050)", new Uri("http://10.0.2.2:5109")),
#else
        ("JM", "Jamaica", new Uri("https://home-jm.vnti.example")),
        ("TT", "Trinidad and Tobago", new Uri("https://home-tt.vnti.example")),
        ("BB", "Barbados", new Uri("https://home-bb.vnti.example")),
        ("JO", "Jordan", new Uri("https://home-jo.vnti.example")),
#endif
    ];

    public static string HomeCountry => Preferences.Default.Get(HomeCountryKey, Members[0].Country);

    /// <summary>The home service address: the one set on the settings screen, else the build's address for the home country.</summary>
    public static Uri HomeBaseUrl => Preferences.Default.Get<string?>(HomeUrlKey, null) is { } saved
        ? new Uri(saved)
        : Members.FirstOrDefault(m => m.Country == HomeCountry).DefaultUrl ?? Members[0].DefaultUrl;

    public static void SetHome(string country, Uri? url)
    {
        Preferences.Default.Set(HomeCountryKey, country);
        if (url is null)
        {
            Preferences.Default.Remove(HomeUrlKey);
        }
        else
        {
            Preferences.Default.Set(HomeUrlKey, url.ToString().TrimEnd('/'));
        }
    }
}
