namespace Vnti.Wallet.App;

/// <summary>
/// Where the app finds the platform (ADR-031): the traveller's own home country's traveller service. A national of a
/// non-member country picks the member country they apply to. Debug builds use the local pilot stack: through the Android
/// emulator's address for the development machine (10.0.2.2), or through localhost on a real phone, which `adb reverse`
/// carries over the cable; the first screen changes it. Release builds use each member's published address.
/// </summary>
public static class AppSettings
{
    private const string HomeCountryKey = "home_country";
    private const string HomeUrlKey = "home_url";
    private const string NationalityKey = "nationality";
#if DEBUG
    private const string TestHostKey = "test_host";
#endif

    /// <summary>The member countries the app offers, with their traveller service addresses for this build.</summary>
    public static IReadOnlyList<(string Country, string Name, Uri DefaultUrl)> Members =>
    [
#if DEBUG
        ("JM", "Jamaica (synthetic pilot)", Local(5101)),
        ("TT", "Trinidad and Tobago (synthetic pilot)", Local(5102)),
        ("BB", "Barbados (synthetic pilot)", Local(5103)),
        ("GY", "Guyana (synthetic pilot)", Local(5104)),
        ("BS", "Bahamas (synthetic pilot)", Local(5105)),
        ("HT", "Haiti (synthetic pilot)", Local(5106)),
        ("SR", "Suriname (synthetic pilot)", Local(5107)),
        ("BZ", "Belize (synthetic pilot)", Local(5108)),
        ("JO", "Jordan (synthetic pilot)", Local(5109)),
        ("KE", "Kenya (synthetic pilot)", Local(5121)),
        ("RW", "Rwanda (synthetic pilot)", Local(5122)),
        ("UG", "Uganda (synthetic pilot)", Local(5123)),
        ("GH", "Ghana (synthetic pilot)", Local(5124)),
        ("NG", "Nigeria (synthetic pilot)", Local(5125)),
        ("SN", "Senegal (synthetic pilot)", Local(5126)),
        ("CI", "Côte d'Ivoire (synthetic pilot)", Local(5127)),
        ("AO", "Angola (synthetic pilot)", Local(5128)),
        ("ZM", "Zambia (synthetic pilot)", Local(5129)),
        ("ZA", "South Africa (synthetic pilot)", Local(5130)),
#else
        ("JM", "Jamaica", new Uri("https://home-jm.vnti.example")),
        ("TT", "Trinidad and Tobago", new Uri("https://home-tt.vnti.example")),
        ("BB", "Barbados", new Uri("https://home-bb.vnti.example")),
        ("GY", "Guyana", new Uri("https://home-gy.vnti.example")),
        ("BS", "Bahamas", new Uri("https://home-bs.vnti.example")),
        ("HT", "Haiti", new Uri("https://home-ht.vnti.example")),
        ("SR", "Suriname", new Uri("https://home-sr.vnti.example")),
        ("BZ", "Belize", new Uri("https://home-bz.vnti.example")),
        ("JO", "Jordan", new Uri("https://home-jo.vnti.example")),
        ("KE", "Kenya", new Uri("https://home-ke.vnti.example")),
        ("RW", "Rwanda", new Uri("https://home-rw.vnti.example")),
        ("UG", "Uganda", new Uri("https://home-ug.vnti.example")),
        ("GH", "Ghana", new Uri("https://home-gh.vnti.example")),
        ("NG", "Nigeria", new Uri("https://home-ng.vnti.example")),
        ("SN", "Senegal", new Uri("https://home-sn.vnti.example")),
        ("CI", "Côte d'Ivoire", new Uri("https://home-ci.vnti.example")),
        ("AO", "Angola", new Uri("https://home-ao.vnti.example")),
        ("ZM", "Zambia", new Uri("https://home-zm.vnti.example")),
        ("ZA", "South Africa", new Uri("https://home-za.vnti.example")),
#endif
    ];

    /// <summary>The nationality of the last sign-in on this phone (a member's code or "OTHER"); null before the first one.</summary>
    public static string? LastNationality
    {
        get => Preferences.Default.Get<string?>(NationalityKey, null);
        set
        {
            if (value is null)
            {
                Preferences.Default.Remove(NationalityKey);
            }
            else
            {
                Preferences.Default.Set(NationalityKey, value);
            }
        }
    }

#if DEBUG
    /// <summary>The computer that runs the local stack. Setting it also drops an address typed on the settings screen.</summary>
    public static string TestHost
    {
        get => Preferences.Default.Get(TestHostKey, DeviceInfo.Current.DeviceType == DeviceType.Virtual ? "10.0.2.2" : "localhost");
        set
        {
            Preferences.Default.Remove(HomeUrlKey);
            if (string.IsNullOrEmpty(value))
            {
                Preferences.Default.Remove(TestHostKey);
            }
            else
            {
                Preferences.Default.Set(TestHostKey, value);
            }
        }
    }

    private static Uri Local(int port) => new UriBuilder(Uri.UriSchemeHttp, TestHost, port).Uri;
#endif

    public static string HomeCountry => Preferences.Default.Get(HomeCountryKey, Members[0].Country);

    /// <summary>The home service address: the one set on the settings screen, else the build's address for the home country.</summary>
    public static Uri HomeBaseUrl => Preferences.Default.Get<string?>(HomeUrlKey, null) is { } saved
        ? new Uri(saved)
        : Members.FirstOrDefault(m => m.Country == HomeCountry).DefaultUrl ?? Members[0].DefaultUrl;

    /// <summary>Makes a country the home; an address typed for that same country on the settings screen stays.</summary>
    public static void UseHome(string country)
    {
        if (country != HomeCountry)
        {
            SetHome(country, null);
        }
        else
        {
            Preferences.Default.Set(HomeCountryKey, country);
        }
    }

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
