using Vnti.Wallet.Core;

namespace Vnti.Wallet.App.Pages;

/// <summary>The traveller's authorisations, and a field to open a link that was copied rather than tapped.</summary>
public sealed class CredentialsPage : ContentPage
{
    private readonly WalletClient _wallet;
    private readonly ICredentialStore _store;
    private readonly DeepLinkRouter _router;
    private readonly VerticalStackLayout _list = new() { Spacing = 12 };
    private readonly Entry _link = new() { Placeholder = L.T("app.wallet.linkHint"), FlowDirection = FlowDirection.LeftToRight };

    public CredentialsPage(WalletClient wallet, ICredentialStore store, DeepLinkRouter router, IServiceProvider services)
    {
        _wallet = wallet;
        _store = store;
        _router = router;
        Title = L.T("app.nav.credentials");
        var open = new Button { Text = L.T("app.wallet.openLink") };
        open.Clicked += async (_, _) =>
        {
            if (!string.IsNullOrWhiteSpace(_link.Text))
            {
                await _router.OpenAsync(_link.Text.Trim());
                _link.Text = string.Empty;
            }
        };
        var scan = new Button { Text = L.T("app.wallet.scan") };
        scan.Clicked += async (_, _) => await Navigation.PushAsync(services.GetRequiredService<ScanPage>());
        _router.CredentialsChanged += async (_, _) => await RefreshAsync();
        var scroll = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = 20,
                Spacing = 16,
                Children =
                {
                    Ui.CountryHeader(),
                    Ui.Note(L.T("app.wallet.lead")),
                    _list,
                    scan,
                    new BoxView { HeightRequest = 1 }.Themed(BoxView.ColorProperty, "Outline"),
                    _link,
                    open,
                },
            },
        };
        Content = new Grid { Children = { scroll, Ui.Ribbon() } };
    }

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
            _list.Children.Add(new Label { Text = L.T("app.wallet.none") });
            return;
        }

        foreach (var credential in credentials)
        {
            var remove = new Button { Text = L.T("trips.remove"), Style = Ui.Style("DangerButton"), HorizontalOptions = LayoutOptions.End };
            remove.Clicked += async (_, _) =>
            {
                if (await DisplayAlertAsync(L.T("app.wallet.remove"), L.T("app.wallet.removeBody"), L.T("trips.remove"), L.T("ui.cancel")))
                {
                    await _wallet.RemoveAsync(credential, CancellationToken.None);
                    await RefreshAsync();
                }
            };
            _list.Children.Add(Ui.Card(
                Ui.SectionTitle(new Uri(credential.Issuer).Host),
                Ui.Note(credential.ValidUntil is { } until ? L.T("applications.validUntil", ("when", L.Date(until))) : L.T("app.wallet.noExpiry")),
                Ui.Note(L.T("app.wallet.claims", ("list", L.Join(credential.DisclosableClaims.Select(PresentPage.NameOf))))),
                remove));
        }
    }
}
