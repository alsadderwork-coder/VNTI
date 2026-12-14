using Vnti.Wallet.App.Services;

namespace Vnti.Wallet.App;

public partial class App : Application
{
    private readonly IServiceProvider _services;

    public App(IServiceProvider services)
    {
        InitializeComponent();
        _services = services;
    }

    protected override Window CreateWindow(IActivationState? activationState) => new(new AppShell(_services));

    /// <summary>Opened from a link or QR code with one of the wallet schemes (see the platform deep link setup).</summary>
    protected override async void OnAppLinkRequestReceived(Uri uri)
    {
        base.OnAppLinkRequestReceived(uri);
        await _services.GetRequiredService<DeepLinkRouter>().OpenAsync(uri.OriginalString);
    }
}
