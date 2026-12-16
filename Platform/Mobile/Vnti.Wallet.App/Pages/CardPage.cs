using System.Globalization;
using Vnti.Wallet.App.Services;

namespace Vnti.Wallet.App.Pages;

/// <summary>
/// The combined card (ADR-028): every valid authorisation in one view, each still signed by its own destination.
/// The moving watermark and the refresh time make a photo of an old screen easier to spot; screenshots are
/// blocked app-wide (FLAG_SECURE in MainActivity). This view is not a travel document.
/// </summary>
public sealed class CardPage : ContentPage
{
    private readonly HomeApi _home;
    private readonly TimeProvider _time;
    private readonly VerticalStackLayout _content = new() { Spacing = 12 };
    private readonly Label _refreshed = new() { Style = Ui.Caption };
    private readonly Label _watermark = new()
    {
        Text = "VNTI",
        FontSize = 64,
        FontAttributes = FontAttributes.Bold,
        Opacity = 0.08,
        InputTransparent = true,
        HorizontalOptions = LayoutOptions.Center,
        VerticalOptions = LayoutOptions.Center,
    };

    private IDispatcherTimer? _timer;

    public CardPage(HomeApi home, TimeProvider time)
    {
        _home = home;
        _time = time;
        Title = "Card";
        var refresh = new RefreshView { Content = new ScrollView { Content = new VerticalStackLayout { Padding = 20, Spacing = 12, Children = { _content, _refreshed } } } };
        refresh.Refreshing += async (_, _) =>
        {
            await Ui.RunAsync(this, null, LoadAsync);
            refresh.IsRefreshing = false;
        };
        var grid = new Grid();
        grid.Children.Add(refresh);
        grid.Children.Add(_watermark);
        Content = grid;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        _timer = Dispatcher.CreateTimer();
        _timer.Interval = TimeSpan.FromMilliseconds(50);
        _timer.Tick += (_, _) => Animate();
        _timer.Start();
        await Ui.RunAsync(this, null, LoadAsync);
    }

    protected override void OnDisappearing()
    {
        _timer?.Stop();
        _timer = null;
        base.OnDisappearing();
    }

    /// <summary>The watermark turns and drifts with the clock, so a still image never matches the live screen.</summary>
    private void Animate()
    {
        var seconds = _time.GetUtcNow().ToUnixTimeMilliseconds() / 1000.0;
        _watermark.Rotation = (seconds * 12) % 360;
        _watermark.TranslationX = Math.Sin(seconds / 2) * 60;
        _watermark.TranslationY = Math.Cos(seconds / 3) * 120;
    }

    private async Task LoadAsync()
    {
        var card = await _home.CardAsync(CancellationToken.None);
        _content.Children.Clear();
        _content.Children.Add(Ui.Heading($"{card.Surname}, {card.GivenNames}"));
        if (card.Card is { } issued)
        {
            // ADR-035: the card number and validity from the home service; the printed card's state when the country prints.
            // The card face: VNTI design on the card background (ADR-035, no APEC artwork), white text on the brand gradient.
            var face = new Grid { HeightRequest = 210 };
            face.Add(new Image { Source = "card_background.png", Aspect = Aspect.AspectFill });
            face.Add(new VerticalStackLayout
            {
                Padding = new Thickness(20, 18),
                Spacing = 6,
                Children =
                {
                    new HorizontalStackLayout { Spacing = 10, Children = { new Image { Source = "vnti_mark.png", HeightRequest = 28, WidthRequest = 28 }, new Label { Text = $"PRE-CLEARANCE CARD · {issued.HomeCountry}", TextColor = Colors.White, FontAttributes = FontAttributes.Bold, FontSize = 12, CharacterSpacing = 1.5, VerticalOptions = LayoutOptions.Center } } },
                    new Label { Text = $"{card.Surname}, {card.GivenNames}", TextColor = Colors.White, FontSize = 20, FontAttributes = FontAttributes.Bold, Margin = new Thickness(0, 18, 0, 0) },
                    new Label { Text = issued.CardNumber, TextColor = Colors.White, FontFamily = "monospace", FontSize = 18, CharacterSpacing = 2 },
                    new Label { Text = $"Valid until {issued.ValidUntil.LocalDateTime.ToString("d MMM yyyy", CultureInfo.CurrentCulture)}", TextColor = Colors.White.WithAlpha(0.85f), FontSize = 13 },
                },
            });
            _content.Children.Add(new Border { StrokeThickness = 0, StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 18 }, Content = face, Shadow = new Shadow { Brush = Colors.Black, Opacity = 0.18f, Radius = 18, Offset = new Point(0, 8) } });
            var latest = issued.PrintOrders.OrderByDescending(o => o.RequestedAt).FirstOrDefault();
            _content.Children.Add(Ui.Note(!issued.PhysicalCards
                ? "Your home country issues this card in the app only."
                : latest is null ? "No printed card ordered yet." : $"Printed card version {latest.CardVersion}: {latest.Status}{(latest.Detail is { } note ? $" ({note})" : string.Empty)}"));
        }

        _content.Children.Add(Ui.Note($"Born {card.DateOfBirth.ToString("d MMM yyyy", CultureInfo.CurrentCulture)} · {card.Nationality}"));
        if (card.DocumentNumberMasked is { } number)
        {
            _content.Children.Add(Ui.Note($"Passport {card.DocumentIssuingCountry} {number}{(card.DocumentExpiresOn is { } exp ? $" · expires {exp.ToString("d MMM yyyy", CultureInfo.CurrentCulture)}" : string.Empty)}"));
        }

        if (card.HomeAttestationCountry is { } home)
        {
            _content.Children.Add(Ui.Note($"Home-country attestation: {home}{(card.HomeAttestationExpiresAt is { } until ? $", until {until.LocalDateTime.ToString("d MMM yyyy", CultureInfo.CurrentCulture)}" : string.Empty)}"));
        }

        if (card.Destinations.Count == 0)
        {
            _content.Children.Add(Ui.Note("No valid authorisations yet."));
        }

        foreach (var d in card.Destinations)
        {
            var lines = new List<IView>
            {
                new Label { Text = d.Destination, FontSize = 22, FontAttributes = FontAttributes.Bold },
                Ui.Note($"{d.ProductCode} · {d.AuthorisationReference}"),
            };
            if (d.ValidUntil is { } until)
            {
                lines.Add(new Label { Text = $"Valid until {until.LocalDateTime.ToString("d MMM yyyy", CultureInfo.CurrentCulture)}" });
            }

            if (d.FastTrack)
            {
                lines.Add(new Label { Text = "Fast track", FontAttributes = FontAttributes.Bold, TextColor = Colors.DarkGreen });
                if (d.FastTrackLanes is { } lanes)
                {
                    lines.Add(Ui.Note(lanes));
                }
            }

            _content.Children.Add(Ui.Card([.. lines]));
        }

        _content.Children.Add(Ui.Note("Each authorisation is signed by its own destination. Border staff check the destination's credential from your wallet, not this screen."));
        _refreshed.Text = $"Last refreshed {_time.GetLocalNow().ToString("d MMM yyyy HH:mm:ss", CultureInfo.CurrentCulture)} (pull down to refresh)";
    }
}
