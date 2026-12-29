using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Views;

namespace Vnti.Wallet.App;

// Custom schemes from OpenID4VCI 1.0 (credential offer) and OpenID4VP 1.0 (authorization request). Any app can
// declare the same schemes, so Android may ask the traveller which wallet to use (ADR-026 assumption A27).
[Activity(
    Theme = "@style/Maui.SplashTheme",
    MainLauncher = true,
    Exported = true,
    LaunchMode = LaunchMode.SingleTask,
    ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
[IntentFilter([Intent.ActionView], Categories = [Intent.CategoryDefault, Intent.CategoryBrowsable], DataScheme = "openid-credential-offer")]
[IntentFilter([Intent.ActionView], Categories = [Intent.CategoryDefault, Intent.CategoryBrowsable], DataScheme = "openid4vp")]
public class MainActivity : MauiAppCompatActivity
{
    /// <summary>Android's own dialogs (calendar, clock, permissions of the app's libraries) speak the app's language too (ADR-079).</summary>
    protected override void AttachBaseContext(Context? @base)
    {
        if (@base?.Resources?.Configuration is not { } current)
        {
            base.AttachBaseContext(@base);
            return;
        }

        var configuration = new Android.Content.Res.Configuration(current);
        configuration.SetLocale(L.Locale);
        base.AttachBaseContext(@base.CreateConfigurationContext(configuration));
    }

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);

        Protect(Window);
    }

    /// <summary>ADR-028: no screenshots, screen recording or recent-apps thumbnails of any screen (card, credentials, passport data).</summary>
    internal static void Protect(Android.Views.Window? window)
    {
#if DEBUG && VNTI_MIRRORING
        // Built on request, to test a real phone from a computer: -p:VntiAllowMirroring=true (local-stack.md).
        return;
#else
#if DEBUG
        // A test build on an emulator holds synthetic data only; CI takes pictures of its screens there (ADR-078).
        if (DeviceInfo.Current.DeviceType == DeviceType.Virtual)
        {
            return;
        }
#endif
        window?.SetFlags(WindowManagerFlags.Secure, WindowManagerFlags.Secure);
#endif
    }
}
