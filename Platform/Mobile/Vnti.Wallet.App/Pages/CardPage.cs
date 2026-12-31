namespace Vnti.Wallet.App.Pages;

/// <summary>
/// The combined card (ADR-028, ADR-098): the issued card, turned with its button, and what can be done with it.
/// The moving watermark and the refresh time make a photo of an old screen easier to spot; screenshots are
/// blocked app-wide (FLAG_SECURE in MainActivity). This view is not a travel document.
/// </summary>
public sealed class CardPage : LivePage
{
    private readonly HomeApi _home;
    private readonly TimeProvider _time;
    private readonly VerticalStackLayout _content = new() { Spacing = 12 };
    private readonly Watermark _watermark = new();

    private IDispatcherTimer? _timer;

    public CardPage(HomeApi home, TimeProvider time)
    {
        _home = home;
        _time = time;
        Title = L.T("nav.card");
        Content = Pulled(_content);
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _timer = Dispatcher.CreateTimer();
        _timer.Interval = TimeSpan.FromMilliseconds(50);
        _timer.Tick += (_, _) => _watermark.Move(_time.GetUtcNow());
        _timer.Start();
    }

    protected override void OnDisappearing()
    {
        _timer?.Stop();
        _timer = null;
        base.OnDisappearing();
    }

    protected override async Task LoadAsync()
    {
        var card = await _home.CardAsync(CancellationToken.None);
        (_watermark.Parent as Layout)?.Children.Remove(_watermark);
        _content.Children.Clear();
        foreach (var view in card is null ? None() : Views(card))
        {
            _content.Children.Add(view);
        }
    }

    private static IEnumerable<IView> None() =>
    [
        Ui.Empty(L.T("card.noProfile"), Ui.Pressed(new Button { Text = L.T("nav.profile") }, () => Shell.Current.GoToAsync(AppShell.Profile))),
    ];

    /// <summary>The card and what can be done with it; nothing on it is repeated below (ADR-098).</summary>
    private IEnumerable<IView> Views(CombinedCard card)
    {
        if (card.Card is not { } issued)
        {
            return [Ui.Empty(L.T("card.none"))];
        }

        List<IView> views = [new Grid { Children = { new CardFace(_home, card, issued, turns: true), _watermark } }];
        if (issued.PhoneWallet && card.Destinations.Count > 0 && DeviceInfo.Current.Platform == DevicePlatform.Android)
        {
            views.Add(PhoneWallet());
        }

        return [.. views, .. Printed(issued)];
    }

    /// <summary>ADR-082: says what Google will receive, then opens Google Wallet with the card in the link.</summary>
    private ImageButton PhoneWallet()
    {
        // Google's own artwork, unchanged, at its own size with the clear space its brand rules ask for.
        var add = new ImageButton
        {
            Source = L.Language == "ar" ? "google_wallet_ar.png" : "google_wallet_en.png",
            HeightRequest = 50,
            Margin = 8,
            BackgroundColor = Colors.Transparent,
            Aspect = Aspect.AspectFit,
            HorizontalOptions = LayoutOptions.Center,
        };
        SemanticProperties.SetDescription(add, L.T("app.card.googleWallet"));
        add.Clicked += async (_, _) => await Ui.RunAsync(this, add, async () =>
        {
            if (await DisplayAlertAsync(L.T("app.card.googleWallet"), L.T("app.card.googleWalletConsent"), L.T("app.card.googleWalletAgree"), L.T("ui.cancel")))
            {
                await Launcher.Default.OpenAsync(new Uri((await _home.PhoneWalletAsync(CancellationToken.None)).Url));
            }
        });
        return add;
    }

    /// <summary>The printed card, where the country prints one: each order and its state, and a new order once every country has decided.</summary>
    private IEnumerable<IView> Printed(IssuedCard issued)
    {
        foreach (var order in issued.PrintOrders.OrderByDescending(o => o.RequestedAt))
        {
            yield return Ui.Card(
                Ui.TitleWithChip(L.T(order.Reason == "reprint" ? "card.issued.reprint" : "card.issued.firstIssue", ("version", order.CardVersion)), L.T($"card.print.{order.Status}"), Ui.ToneOf(order.Status)),
                Ui.Note(order.Detail is { } detail ? $"{L.DateTime(order.UpdatedAt)} · {detail}" : L.DateTime(order.UpdatedAt)));
        }

        if (issued.OrderBlocked == "undecided")
        {
            yield return Ui.Note(L.T("card.order.undecided"));
        }

        if (issued.CanOrder)
        {
            var order = new Button { Text = L.T("card.order.button"), Style = Ui.Style("SecondaryButton") };
            order.Clicked += async (_, _) => await Ui.RunAsync(this, order, async () =>
                await Navigation.PushAsync(new CardOrderPage(_home, await _home.ProfileAsync(CancellationToken.None), await _home.CitiesAsync(CancellationToken.None), issued.PrintOrders.Count > 0)));
            yield return order;
        }
    }
}
