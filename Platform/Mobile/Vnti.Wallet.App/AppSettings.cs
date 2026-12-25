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
    private const string NationalityKey = "nationality";
    private const string ThemeKey = "theme";
#if DEBUG
    private const string TestHostKey = "test_host";
#endif

    /// <summary>Where each member country's traveller service is, for this build. Which of them are members today comes from the published list (this is only the address book).</summary>
    public static IReadOnlyList<(string Country, Uri Address)> Members =>
    [
#if DEBUG
        ("JM", Local(5101)),
        ("TT", Local(5102)),
        ("BB", Local(5103)),
        ("GY", Local(5104)),
        ("BS", Local(5105)),
        ("HT", Local(5106)),
        ("SR", Local(5107)),
        ("BZ", Local(5108)),
        ("JO", Local(5109)),
        ("KE", Local(5121)),
        ("RW", Local(5122)),
        ("UG", Local(5123)),
        ("GH", Local(5124)),
        ("NG", Local(5125)),
        ("SN", Local(5126)),
        ("CI", Local(5127)),
        ("AO", Local(5128)),
        ("ZM", Local(5129)),
        ("ZA", Local(5130)),
#else
        ("JM", new Uri("https://home-jm.vnti.example")),
        ("TT", new Uri("https://home-tt.vnti.example")),
        ("BB", new Uri("https://home-bb.vnti.example")),
        ("GY", new Uri("https://home-gy.vnti.example")),
        ("BS", new Uri("https://home-bs.vnti.example")),
        ("HT", new Uri("https://home-ht.vnti.example")),
        ("SR", new Uri("https://home-sr.vnti.example")),
        ("BZ", new Uri("https://home-bz.vnti.example")),
        ("JO", new Uri("https://home-jo.vnti.example")),
        ("KE", new Uri("https://home-ke.vnti.example")),
        ("RW", new Uri("https://home-rw.vnti.example")),
        ("UG", new Uri("https://home-ug.vnti.example")),
        ("GH", new Uri("https://home-gh.vnti.example")),
        ("NG", new Uri("https://home-ng.vnti.example")),
        ("SN", new Uri("https://home-sn.vnti.example")),
        ("CI", new Uri("https://home-ci.vnti.example")),
        ("AO", new Uri("https://home-ao.vnti.example")),
        ("ZM", new Uri("https://home-zm.vnti.example")),
        ("ZA", new Uri("https://home-za.vnti.example")),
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

    /// <summary>Light or dark as chosen in Settings; the phone's own setting before that.</summary>
    public static AppTheme Theme => Preferences.Default.Get(ThemeKey, string.Empty) switch { "light" => AppTheme.Light, "dark" => AppTheme.Dark, _ => AppTheme.Unspecified };

    /// <summary>The other one of light and dark; back at the phone's own setting, the app follows the phone again.</summary>
    public static void SwitchTheme()
    {
        var app = Application.Current!;
        var next = app.RequestedTheme == AppTheme.Dark ? AppTheme.Light : AppTheme.Dark;
        Preferences.Default.Set(ThemeKey, next == app.PlatformAppTheme ? string.Empty : next == AppTheme.Dark ? "dark" : "light");
        app.UserAppTheme = Theme;
    }

#if DEBUG
    /// <summary>The computer that runs the local stack.</summary>
    public static string TestHost
    {
        get => Preferences.Default.Get(TestHostKey, DeviceInfo.Current.DeviceType == DeviceType.Virtual ? "10.0.2.2" : "localhost");
        set
        {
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

    public static Uri HomeBaseUrl => Members.FirstOrDefault(m => m.Country == HomeCountry).Address ?? Members[0].Address;

    /// <summary>The country that keeps the profile: its service is the one the app talks to.</summary>
    public static void UseHome(string country) => Preferences.Default.Set(HomeCountryKey, country);
}
