using Vnti.Wallet.App.Services;
using Vnti.Wallet.Core;

namespace Vnti.Wallet.App.Pages;

/// <summary>The traveller's authorisations, and a field to open a link that was copied rather than tapped.</summary>
public sealed class CredentialsPage : ContentPage
{
    private readonly WalletClient _wallet;
    private readonly ICredentialStore _store;
    private readonly DeepLinkRouter _router;
    private readonly VerticalStackLayout _list = new() { Spacing = 12 };
    private readonly Entry _link = new() { Placeholder = "Paste an offer or request link" };

    public CredentialsPage(WalletClient wallet, ICredentialStore store, DeepLinkRouter router, IServiceProvider services)
    {
        _wallet = wallet;
        _store = store;
        _router = router;
        Title = "Authorisations";
        var open = new Button { Text = "Open link" };
        open.Clicked += async (_, _) =>
        {
            if (!string.IsNullOrWhiteSpace(_link.Text))
            {
                await _router.OpenAsync(_link.Text.Trim());
                _link.Text = string.Empty;
            }
        };
        var scan = new Button { Text = "Scan QR code" };
        scan.Clicked += async (_, _) => await Navigation.PushAsync(services.GetRequiredService<ScanPage>());
        _router.CredentialsChanged += async (_, _) => await RefreshAsync();
        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = 20,
                Spacing = 16,
                Children =
                {
                    new Label { Text = "Destination authorisations you hold. Each one is shown to a verifier only when you approve it.", Style = Caption },
                    _list,
                    scan,
                    new BoxView { HeightRequest = 1, Color = Colors.LightGray },
                    _link,
                    open,
                },
            },
        };
    }

    private static Style? Caption => Application.Current?.Resources.TryGetValue("Caption", out var style) == true ? style as Style : null;

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await RefreshAsync();
    }

    private async Task RefreshAsync()
    {
        var credentials = await _store.ListAsync(CancellationToken.None);
        _list.Children.Clear();
        if (credentials.Count == 0)
        {
            _list.Children.Add(new Label { Text = "No authorisations yet. Open a granted application and tap Add to wallet, or scan the offer's QR code." });
            return;
        }

        foreach (var credential in credentials)
        {
            var remove = new Button { Text = "Remove", BackgroundColor = Colors.Transparent, TextColor = Colors.DarkRed, HorizontalOptions = LayoutOptions.End };
            remove.Clicked += async (_, _) =>
            {
                if (await DisplayAlertAsync("Remove authorisation", "The credential and its key are deleted from this device. The authorisation itself stays valid; ask the destination for a new offer to add it again.", "Remove", "Cancel"))
                {
                    await _wallet.RemoveAsync(credential, CancellationToken.None);
                    await RefreshAsync();
                }
            };
            _list.Children.Add(new Border
            {
                Padding = 14,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 10 },
                Content = new VerticalStackLayout
                {
                    Spacing = 4,
                    Children =
                    {
                        new Label { Text = new Uri(credential.Issuer).Host, FontAttributes = FontAttributes.Bold, FontSize = 17 },
                        new Label { Text = credential.ValidUntil is { } until ? $"Valid until {until.LocalDateTime:d MMM yyyy}" : "No expiry date", Style = Caption },
                        new Label { Text = $"Can disclose: {string.Join(", ", credential.DisclosableClaims)}", Style = Caption },
                        remove,
                    },
                },
            });
        }
    }
}
