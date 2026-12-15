namespace Vnti.Wallet.App;

/// <summary>
/// Where the app finds the platform. Debug builds default to the local pilot stack through the Android
/// emulator's address for the development machine (10.0.2.2); a phone on the same network needs the
/// machine's LAN address, set on the app's settings screen. Release builds use the production Hub URL.
/// </summary>
public static class AppSettings
{
    private const string HubUrlKey = "hub_url";
#if DEBUG
    private const string DefaultHubUrl = "http://10.0.2.2:5100";
#else
    private const string DefaultHubUrl = "https://hub.vnti.example";
#endif

    public static Uri HubBaseUrl => new(Preferences.Default.Get(HubUrlKey, DefaultHubUrl));

    public static void SetHubBaseUrl(Uri value) => Preferences.Default.Set(HubUrlKey, value.ToString().TrimEnd('/'));
}
