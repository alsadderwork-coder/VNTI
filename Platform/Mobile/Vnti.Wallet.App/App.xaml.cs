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
        _window.Stopped += (_, _) => _api.Vault.Left();
        _window.Resumed += async (_, _) => await ReturnedAsync();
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

    /// <summary>After the password: into the app, and once the offer to open it with the fingerprint, face or screen lock next time (ADR-096).</summary>
    public async Task EnterSignedInAsync()
    {
        await EnterAsync();
        if (_session is { } session && _window?.Page is AppShell shell && _api.Vault.OfferDue)
        {
            _api.Vault.OfferDue = false;
            if (await shell.DisplayAlertAsync(L.T("app.unlock.turnOn"), L.T("app.unlock.offer"), L.T("app.unlock.yes"), L.T("app.unlock.later")) && await _api.Vault.TurnOnAsync(session))
            {
                Ui.Toast(L.T("app.unlock.on"));
            }
        }
    }

    /// <summary>Who is signed in, for the settings.</summary>
    internal TravellerSessionView? Session => _session;

    /// <summary>Back from the sign-in page to the locked app.</summary>
    internal Task UnlockAsync()
    {
        ShowUnlock();
        return Task.CompletedTask;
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
        if (_window?.Page is not AppShell || _api.Vault.IsLocked)
        {
            _pendingLink = uri;
            return;
        }

        await _services.GetRequiredService<DeepLinkRouter>().OpenAsync(uri.OriginalString);
    }

    /// <summary>Plays the opening while the saved session is restored, then shows the app, the first screen or the error page; the unlock first when it is on.</summary>
    private async Task StartAsync(OpeningPage opening)
    {
        if (await _api.Vault.LockAtStartAsync())
        {
            _api.Lock();
            CountryLook.Use(AppSettings.HomeCountry);
            await opening.PlayAsync(Task.CompletedTask);
            _opened = true;
            ShowUnlock();
            return;
        }

        var restoring = _api.RestoreAsync();
        await opening.PlayAsync(restoring);
        await RestoredAsync(restoring, () =>
        {
            var again = new OpeningPage();
            _window!.Page = again;
            return StartAsync(again);
        });
    }

    /// <summary>The saved session is back, has ended, or could not be asked for.</summary>
    private async Task RestoredAsync(Task<TravellerSessionView?> restoring, Func<Task> again)
    {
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
                    return again();
                }, (L.T("app.error.toLogin"), ShowSignIn)),
            };
        }
    }

    /// <summary>The app was in the background: after five minutes it is locked, over what was open (ADR-096).</summary>
    private async Task ReturnedAsync()
    {
        var was = _api.Vault.IsLocked;
        if (!_api.Vault.Returned() || was || _window?.Page is not AppShell shell)
        {
            return;
        }

        _api.Lock();
        UnlockPage? page = null;
        page = new UnlockPage(_api.Vault, async () =>
        {
            await Ui.CloseOverAsync(page!);
            await OpenPendingAsync();
        }, ShowPassword, ForgetSignIn);
        await Ui.OpenOverAsync(shell.Navigation, page);
    }

    private void ShowUnlock()
    {
        if (_window is not null)
        {
            Ui.Uncovered();
            CountryLook.Use(AppSettings.HomeCountry);
            _window.Page = new UnlockPage(_api.Vault, ContinueAsync, ShowPassword, ForgetSignIn);
        }
    }

    private Task ContinueAsync()
    {
        _opened = false;
        return RestoredAsync(_api.RestoreAsync(quiet: false), ContinueAsync);
    }

    /// <summary>The password instead of the unlock, at the country of the last sign-in.</summary>
    private void ShowPassword(string? why)
    {
        _session = null;
        ShowSignIn();
        if (_window?.Page is NavigationPage pages && AppSettings.LastNationality is { } nationality)
        {
            var choice = NationalityChoice.Of(nationality);
            _ = pages.PushAsync(new LoginPage(_api, choice.AsksWhereToApply ? choice with { ApplyingTo = AppSettings.HomeCountry } : choice, news: why, warning: true), animated: false);
        }
    }

    private void ForgetSignIn()
    {
        _session = null;
        _api.Forget();
        ShowSignIn();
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
        await OpenPendingAsync();
    }

    private async Task OpenPendingAsync()
    {
        if (Interlocked.Exchange(ref _pendingLink, null) is { } link)
        {
            await _services.GetRequiredService<DeepLinkRouter>().OpenAsync(link.OriginalString);
        }
    }
}
