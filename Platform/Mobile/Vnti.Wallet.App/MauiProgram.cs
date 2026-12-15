using Microsoft.Maui.LifecycleEvents;
using Vnti.Wallet.App.Pages;
using Vnti.Wallet.App.Services;
using Vnti.Wallet.Core;

namespace Vnti.Wallet.App;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder.UseMauiApp<App>().ConfigureLifecycleEvents(lifecycle =>
        {
#if ANDROID
            // Links with the wallet schemes start or resume the activity (Platforms/Android/MainActivity.cs).
            lifecycle.AddAndroid(android =>
            {
                android.OnCreate((activity, _) => Forward(activity.Intent));
                android.OnNewIntent((_, intent) => Forward(intent));
            });
#elif IOS
            // Legacy (non-scene) lifecycle: Info.plist declares no UIApplicationSceneManifest. Not compiled in
            // this repository's CI; build and test on a Mac (ADR-026).
            lifecycle.AddiOS(ios => ios.OpenUrl((_, url, _) =>
            {
                if (Uri.TryCreate(url.AbsoluteString, UriKind.Absolute, out var uri))
                {
                    Application.Current?.SendOnAppLinkRequestReceived(uri);
                }

                return true;
            }));
#endif
        });

        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton(_ => new HttpClient { Timeout = TimeSpan.FromSeconds(30) });
        builder.Services.AddSingleton<IHolderKeyStore, SecureStorageHolderKeyStore>();
        builder.Services.AddSingleton<ICredentialStore, SecureStorageCredentialStore>();
#if DEBUG
        // The local pilot stack serves plain http; release builds refuse it.
        builder.Services.AddSingleton(new WalletOptions { AllowHttp = true });
#else
        builder.Services.AddSingleton(new WalletOptions());
#endif
        builder.Services.AddSingleton<ITrustAnchors>(sp => new HubTrustAnchors(sp.GetRequiredService<HttpClient>(), AppSettings.HubBaseUrl));
        builder.Services.AddSingleton<WalletClient>();
        builder.Services.AddSingleton<DeepLinkRouter>();
        builder.Services.AddTransient<CredentialsPage>();
        builder.Services.AddTransient<PresentPage>();
        return builder.Build();
    }

#if ANDROID
    private static void Forward(Android.Content.Intent? intent)
    {
        if (intent?.Action == Android.Content.Intent.ActionView && intent.Data?.ToString() is { } link && Uri.TryCreate(link, UriKind.Absolute, out var uri))
        {
            Application.Current?.SendOnAppLinkRequestReceived(uri);
        }
    }
#endif
}
