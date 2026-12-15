using Vnti.Wallet.App.Pages;
using Vnti.Wallet.App.Services;

namespace Vnti.Wallet.App;

public partial class App : Application
{
    private readonly IServiceProvider _services;
    private Window? _window;
    private Uri? _pendingLink;

    public App(IServiceProvider services)
    {
        InitializeComponent();
        _services = services;
        _services.GetRequiredService<HomeApi>().SessionEnded += (_, _) => MainThread.BeginInvokeOnMainThread(ShowSignIn);
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        // Shown while the saved session is restored: the brand mark on the brand gradient, continuing the splash screen.
        _window = new Window(new ContentPage
        {
            Background = Pages.Ui.BrandGradient,
            Content = new VerticalStackLayout
            {
                Spacing = 24,
                VerticalOptions = LayoutOptions.Center,
                HorizontalOptions = LayoutOptions.Center,
                Children =
                {
                    new Image { Source = "vnti_mark.png", HeightRequest = 96, WidthRequest = 96 },
                    new ActivityIndicator { IsRunning = true, Color = Colors.White },
                },
            },
        }) { Title = "VNTI" };
        _window.Created += async (_, _) =>
        {
            var restored = false;
            try
            {
                restored = await _services.GetRequiredService<HomeApi>().RestoreAsync();
            }
            catch (HttpRequestException)
            {
            }

            if (restored)
            {
                ShowApp();
            }
            else
            {
                ShowSignIn();
            }
        };
        return _window;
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
            _window.Page = new NavigationPage(new SignInPage(_services.GetRequiredService<HomeApi>(), ShowApp));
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
