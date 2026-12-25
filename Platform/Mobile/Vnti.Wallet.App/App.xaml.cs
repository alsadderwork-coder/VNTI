using Microsoft.Maui.Controls.PlatformConfiguration.AndroidSpecific;
using Vnti.Wallet.App.Pages;
using Vnti.Wallet.App.Services;

namespace Vnti.Wallet.App;

public partial class App : Microsoft.Maui.Controls.Application
{
    private readonly IServiceProvider _services;
    private Window? _window;
    private Uri? _pendingLink;
    private bool _opened;

    public App(IServiceProvider services)
    {
        InitializeComponent();
        _services = services;
        // Forms scroll above the keyboard (Ui.Page keeps clear of it) instead of being pushed up with their button hidden below it.
        On<Microsoft.Maui.Controls.PlatformConfiguration.Android>().UseWindowSoftInputModeAdjust(WindowSoftInputModeAdjust.Resize);
        _services.GetRequiredService<HomeApi>().SessionEnded += (_, _) => MainThread.BeginInvokeOnMainThread(() =>
        {
            // While the opening plays, StartAsync decides what comes next.
            if (_opened)
            {
                ShowSignIn();
            }
        });
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        // The opening continues the system splash screen while the saved session is restored (ADR-078).
        var opening = new OpeningPage();
        _window = new Window(opening) { Title = "VNTI" };
        _window.Created += async (_, _) => await StartAsync(opening);
        return _window;
    }

    /// <summary>Plays the opening while the saved session is restored, then shows the app, the first screen or the error page.</summary>
    private async Task StartAsync(OpeningPage opening)
    {
        var api = _services.GetRequiredService<HomeApi>();
        var restoring = api.RestoreAsync();
        await opening.PlayAsync(restoring);
        try
        {
            var restored = await restoring;
            _opened = true;
            if (restored)
            {
                ShowApp();
            }
            else
            {
                ShowSignIn();
            }
        }
        catch (Exception e) when (_window is not null)
        {
            var problem = ErrorView.Describe(e) ?? ("Something went wrong", "VNTI could not start. Try again.");
            // Offline with a saved session: say so and keep the session, instead of asking to sign in again.
            _opened = true;
            _window.Page = new ContentPage
            {
                Content = new ErrorView(problem.Title, problem.Reason, "Try again", () =>
                {
                    _opened = false;
                    var again = new OpeningPage();
                    _window.Page = again;
                    return StartAsync(again);
                }, ("Go to login", ShowSignIn)),
            };
        }
    }

    /// <summary>Opened from a link or QR code with one of the wallet schemes (see the platform deep link setup).</summary>
    protected override async void OnAppLinkRequestReceived(Uri uri)
    {
        base.OnAppLinkRequestReceived(uri);
        if (_window?.Page is not AppShell)
        {
            _pendingLink = uri;
            return;
        }

        await _services.GetRequiredService<DeepLinkRouter>().OpenAsync(uri.OriginalString);
    }

    private void ShowSignIn()
    {
        if (_window is not null)
        {
            _window.Page = new NavigationPage(new NationalityPage(_services.GetRequiredService<HomeApi>(), ShowApp));
        }
    }

    private async void ShowApp()
    {
        if (_window is null)
        {
            return;
        }

        _window.Page = new AppShell(_services);
        if (Interlocked.Exchange(ref _pendingLink, null) is { } link)
        {
            await _services.GetRequiredService<DeepLinkRouter>().OpenAsync(link.OriginalString);
        }
    }
}
