using BarcodeScanning;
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
        builder.UseMauiApp<App>().UseBarcodeScanning().ConfigureLifecycleEvents(lifecycle =>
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

#if ANDROID
        builder.ConfigureMauiHandlers(handlers =>
        {
            handlers.AddHandler<Shell, Droid.TabBarRenderer>();
            handlers.AddHandler<DatePicker, Droid.ThemedDatePickerHandler>();
            handlers.AddHandler<TimePicker, Droid.ThemedTimePickerHandler>();
        });
#endif

        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton(_ => new HttpClient(new BusyHandler(new HttpClientHandler())) { Timeout = TimeSpan.FromSeconds(30) });
#if ANDROID
        // Hardware-backed, attested keys (ADR-027); NFC chip reading and on-device MRZ recognition.
        builder.Services.AddSingleton<IHolderKeyStore, Droid.AndroidKeystoreHolderKeyStore>();
        builder.Services.AddSingleton<IPassportChipReader, Droid.NfcPassportChipReader>();
        builder.Services.AddSingleton<IMrzScanner, Droid.MlKitMrzScanner>();
        // The live face check with the home country's real identity provider (ADR-075).
        builder.Services.AddSingleton<IIdentityCapture, Droid.RegulaIdentityCapture>();
        builder.Services.AddSingleton<IDeviceLock, Droid.AndroidDeviceLock>();
#else
        builder.Services.AddSingleton<IHolderKeyStore, SecureStorageHolderKeyStore>();
        builder.Services.AddSingleton<IPassportChipReader, UnsupportedChipReader>();
        builder.Services.AddSingleton<IMrzScanner, UnsupportedMrzScanner>();
        builder.Services.AddSingleton<IIdentityCapture, UnsupportedIdentityCapture>();
        builder.Services.AddSingleton<IDeviceLock, UnsupportedDeviceLock>();
#endif
        builder.Services.AddSingleton<ICredentialStore, SecureStorageCredentialStore>();
#if DEBUG
        // The local pilot stack serves plain http; release builds refuse it.
        builder.Services.AddSingleton(new WalletOptions { AllowHttp = true, HomeCountry = () => AppSettings.HomeCountry });
#else
        builder.Services.AddSingleton(new WalletOptions { HomeCountry = () => AppSettings.HomeCountry });
#endif
        builder.Services.AddSingleton<ITrustAnchors>(sp => new HomeTrustAnchors(sp.GetRequiredService<HttpClient>(), () => AppSettings.HomeBaseUrl));
        // The home country's traveller service is the wallet provider: it attests the app instance and its keys for the issuers (HAIP).
        builder.Services.AddSingleton<IWalletProvider>(sp => new HomeWalletProvider(sp.GetRequiredService<HttpClient>(), () => AppSettings.HomeBaseUrl));
        builder.Services.AddSingleton(sp => new WalletClient(
            sp.GetRequiredService<HttpClient>(),
            sp.GetRequiredService<IHolderKeyStore>(),
            sp.GetRequiredService<ICredentialStore>(),
            sp.GetRequiredService<ITrustAnchors>(),
            sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<WalletOptions>(),
            sp.GetRequiredService<IWalletProvider>()));
        builder.Services.AddSingleton<SessionVault>();
        builder.Services.AddSingleton<HomeApi>();
        builder.Services.AddSingleton<DeepLinkRouter>();
        builder.Services.AddTransient<CredentialsPage>();
        builder.Services.AddTransient<PresentPage>();
        builder.Services.AddTransient<ProfilePage>();
        builder.Services.AddTransient<ApplyPage>();
        builder.Services.AddTransient<ApplicationFlowPage>();
        builder.Services.AddTransient<ServicesPage>();
        builder.Services.AddTransient<DataPage>();
        builder.Services.AddTransient<ApplicationsPage>();
        builder.Services.AddTransient<TripsPage>();
        builder.Services.AddTransient<CardPage>();
        builder.Services.AddTransient<SettingsPage>();
        builder.Services.AddTransient<ScanPage>();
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
