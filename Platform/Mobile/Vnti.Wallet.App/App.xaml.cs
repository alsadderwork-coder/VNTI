using Microsoft.Maui.Controls.PlatformConfiguration.AndroidSpecific;
using Vnti.Wallet.App.Pages;

namespace Vnti.Wallet.App;

public partial class App : Microsoft.Maui.Controls.Application
{
    private readonly IServiceProvider _services;
    private readonly HomeApi _api;
    private Window? _window;
    private Uri? _pendingLink;
    private TravellerSessionView? _session;
    private bool _opened;

    public App(IServiceProvider services)
    {
        InitializeComponent();
        UserAppTheme = AppSettings.Theme;
        CountryLook.Use(null);
        RequestedThemeChanged += (_, _) => CountryLook.Refresh();
        _services = services;
        _api = services.GetRequiredService<HomeApi>();
        // Forms scroll above the keyboard (Ui.Page keeps clear of it) instead of being pushed up with their button hidden below it.
        On<Microsoft.Maui.Controls.PlatformConfiguration.Android>().UseWindowSoftInputModeAdjust(WindowSoftInputModeAdjust.Resize);
        _api.SessionEnded += (_, _) => MainThread.BeginInvokeOnMainThread(() =>
        {
            _session = null;
            // While the opening plays, StartAsync decides what comes next.
            if (_opened)
            {
                ShowSignIn();
            }
        });
    }

    public static App Root => (App)Current!;

    protected override Window CreateWindow(IActivationState? activationState)
    {
        // The opening continues the system splash screen while the saved session is restored (ADR-078).
        var opening = new OpeningPage();
        _window = new Window(opening) { Title = "VNTI", FlowDirection = L.Direction };
        _window.Created += async (_, _) => await StartAsync(opening);
        return _window;
    }

    /// <summary>
    /// After sign-in, and after the first application was sent: the menu shows what is open to this traveller now
    /// (ADR-079), which only the service knows.
    /// </summary>
    public async Task EnterAsync()
    {
        _session = await _api.SessionAsync(CancellationToken.None);
        await ShowAppAsync();
    }

    /// <summary>Draws the app again in the language just chosen, where the traveller was: signed in or not.</summary>
    public async Task ChangeLanguageAsync()
    {
        L.Use(L.Other.Code);
        if (_window is not null)
        {
            _window.FlowDirection = L.Direction;
        }

        if (_session is null)
        {
            ShowSignIn();
            return;
        }

        try
        {
            // The messages VNTI sends follow the language too; the screens do not wait for it.
            await _api.SaveLanguageAsync(L.Language, CancellationToken.None);
        }
        catch (Exception e) when (e is HttpRequestException or HomeException or TaskCanceledException)
        {
        }

        if (_session is not null)
        {
            await ShowAppAsync();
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

    /// <summary>Plays the opening while the saved session is restored, then shows the app, the first screen or the error page.</summary>
    private async Task StartAsync(OpeningPage opening)
    {
        var restoring = _api.RestoreAsync();
        await opening.PlayAsync(restoring);
        try
        {
            _session = await restoring;
            _opened = true;
            if (_session is null)
            {
                ShowSignIn();
            }
            else
            {
                await ShowAppAsync();
            }
        }
        catch (Exception e) when (_window is not null)
        {
            var problem = ErrorView.Describe(e) ?? (L.T("app.error.failed"), L.T("app.error.startBody"));
            // Offline with a saved session: say so and keep the session, instead of asking to sign in again.
            _opened = true;
            _window.Page = new ContentPage
            {
                Content = new ErrorView(problem.Title, problem.Reason, L.T("app.tryAgain"), () =>
                {
                    _opened = false;
                    var again = new OpeningPage();
                    _window.Page = again;
                    return StartAsync(again);
                }, (L.T("app.error.toLogin"), ShowSignIn)),
            };
        }
    }

    private void ShowSignIn()
    {
        if (_window is not null)
        {
            Ui.Uncovered();
            _window.Page = new NavigationPage(new NationalityPage(_api)) { FlowDirection = L.Direction };
        }
    }

    private async Task ShowAppAsync()
    {
        if (_window is null || _session is null)
        {
            return;
        }

        Ui.Uncovered();
        CountryLook.Use(AppSettings.HomeCountry);
        _window.Page = new AppShell(_services, _session.Applied);
        if (Interlocked.Exchange(ref _pendingLink, null) is { } link)
        {
            await _services.GetRequiredService<DeepLinkRouter>().OpenAsync(link.OriginalString);
        }
    }
}
