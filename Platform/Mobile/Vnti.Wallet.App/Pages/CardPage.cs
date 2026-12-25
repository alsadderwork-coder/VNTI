namespace Vnti.Wallet.App.Pages;

/// <summary>
/// The combined card (ADR-028): every valid authorisation in one view, each still signed by its own destination.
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
        var grid = new Grid();
        grid.Children.Add(Pulled(_content));
        grid.Children.Add(_watermark);
        Content = grid;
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

    private IEnumerable<IView> Views(CombinedCard card)
    {
        if (card.Card is { } issued)
        {
            // ADR-035: the card number and validity from the home service, on VNTI's own card design.
            yield return Ui.SectionTitle(L.T("card.issued.title"));
            yield return Face(card, issued);
            yield return Back(card);
            if (issued.PhoneWallet && card.Destinations.Count > 0 && DeviceInfo.Current.Platform == DevicePlatform.Android)
            {
                yield return PhoneWallet();
            }

            foreach (var view in Printed(issued))
            {
                yield return view;
            }
        }

        var passport = card.DocumentNumberMasked is { } number
            ? $"{L.T("card.passport")}: {Countries.Name(card.DocumentIssuingCountry)} {number}{(card.DocumentExpiresOn is { } expires ? $" · {L.Date(expires)}" : string.Empty)}"
            : string.Empty;
        yield return Ui.Card(
            Ui.Heading($"{card.Surname}, {card.GivenNames}"),
            Ui.Note($"{L.T("card.born", ("when", L.Date(card.DateOfBirth)))} · {Countries.Name(card.Nationality)}"),
            Ui.Note(passport));
        if (card.Destinations.Count == 0)
        {
            yield return Ui.Note(L.T("card.none"));
        }

        foreach (var d in card.Destinations)
        {
            var until = d.ValidUntil is { } at ? L.T("card.until", ("when", L.Date(at))) : string.Empty;
            yield return d.FastTrack
                ? Ui.Card(Ui.TitleWithChip(Countries.Name(d.Destination), L.T("card.fastTrack"), "Success"), Ui.Note($"{d.ProductCode} · {d.AuthorisationReference}"), Ui.Note(until), Ui.Note(d.FastTrackLanes ?? string.Empty))
                : Ui.Card(Ui.SectionTitle(Countries.Name(d.Destination)), Ui.Note($"{d.ProductCode} · {d.AuthorisationReference}"), Ui.Note(until));
        }

        yield return Ui.Note(L.T("card.lead"));
        yield return Ui.Note(L.T("card.note", ("when", L.DateTime(card.GeneratedAt))));
    }

    /// <summary>The front: VNTI design on the card background (ADR-035, no APEC artwork). A card always reads from the left.</summary>
    private static Border Face(CombinedCard card, IssuedCard issued)
    {
        // Six countries fit on one line; each further line makes the card a little taller.
        var face = new Grid { HeightRequest = 214 + (28 * ((card.Destinations.Count - 1) / 6)), FlowDirection = FlowDirection.LeftToRight };
        face.Add(new Image { Source = "card_background.png", Aspect = Aspect.AspectFill });
        face.Add(new VerticalStackLayout
        {
            Padding = new Thickness(20, 18),
            Spacing = 6,
            Children =
            {
                new HorizontalStackLayout { Spacing = 10, Children = { new Image { Source = "vnti_mark.png", HeightRequest = 28, WidthRequest = 28 }, new Label { Text = $"{L.T("card.issued.name")} · {issued.HomeCountry}", TextColor = Colors.White, FontAttributes = FontAttributes.Bold, FontSize = 12, VerticalOptions = LayoutOptions.Center } } },
                new Label { Text = $"{L.T("pass.title")} · {L.T("pass.subtitle")}", TextColor = Colors.White.WithAlpha(0.85f), FontSize = 13 },
                Ui.Chips(card.Destinations.Select(d => Country(d.Destination))),
                new Label { Text = $"{card.Surname}, {card.GivenNames}", TextColor = Colors.White, FontSize = 20, FontAttributes = FontAttributes.Bold },
                new Label { Text = issued.CardNumber, TextColor = Colors.White, FontFamily = "monospace", FontSize = 18, CharacterSpacing = 2 },
                new Label { Text = L.T("card.until", ("when", L.Date(issued.ValidUntil))), TextColor = Colors.White.WithAlpha(0.85f), FontSize = 13 },
            },
        });
        return new Border { StrokeThickness = 0, StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 18 }, Content = face, Shadow = new Shadow { Brush = Colors.Black, Opacity = 0.18f, Radius = 18, Offset = new Point(0, 8) } };
    }

    /// <summary>One country that granted, by its code, as on the portal's card.</summary>
    private static Border Country(string code)
    {
        var tag = new Border
        {
            StrokeThickness = 0,
            Padding = new Thickness(8, 3),
            Margin = new Thickness(0, 0, 6, 4),
            BackgroundColor = Colors.White.WithAlpha(0.16f),
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 999 },
            Content = new Label { Text = code, TextColor = Colors.White, FontAttributes = FontAttributes.Bold, FontSize = 12 },
        };
        SemanticProperties.SetDescription(tag, Countries.Name(code));
        return tag;
    }

    private static Border Back(CombinedCard card) => Ui.Card(
    [
        Ui.SectionTitle(L.T("card.issued.back")),
        .. card.Destinations.Select(d => Ui.Row(d.FastTrack ? $"{Countries.Name(d.Destination)} · {L.T("card.fastTrack")}" : Countries.Name(d.Destination), d.ValidUntil is { } until ? L.Date(until) : string.Empty)),
        Ui.Note(L.T("card.issued.backNote")),
    ]);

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

    /// <summary>The printed card, where the country prints one: each order, its state and its address, and a new order once every country has decided.</summary>
    private IEnumerable<IView> Printed(IssuedCard issued)
    {
        if (!issued.PhysicalCards)
        {
            yield return Ui.Note(L.T("card.issued.walletOnly"));
            yield break;
        }

        if (issued.PrintOrders.Count == 0)
        {
            yield return Ui.Note(L.T("card.issued.noOrders"));
        }

        foreach (var order in issued.PrintOrders.OrderByDescending(o => o.RequestedAt))
        {
            yield return Ui.Card(
                Ui.TitleWithChip(L.T(order.Reason == "reprint" ? "card.issued.reprint" : "card.issued.firstIssue", ("version", order.CardVersion)), L.T($"card.print.{order.Status}"), Ui.ToneOf(order.Status)),
                Ui.Note(order.Detail is { } detail ? $"{L.DateTime(order.UpdatedAt)} · {detail}" : L.DateTime(order.UpdatedAt)),
                Ui.Note(order.Delivery is { } to ? L.T("card.order.to", ("address", L.Join([to.AddressLine1, to.City, Countries.Name(to.Country)]))) : string.Empty));
        }

        if (issued.OrderBlocked == "undecided")
        {
            yield return Ui.Note(L.T("card.order.undecided"));
        }

        if (issued.CanOrder)
        {
            var order = new Button { Text = L.T("card.order.button") };
            order.Clicked += async (_, _) => await Ui.RunAsync(this, order, async () =>
                await Navigation.PushAsync(new CardOrderPage(_home, await _home.ProfileAsync(CancellationToken.None), issued.PrintOrders.Count > 0)));
            yield return order;
        }
    }
}
