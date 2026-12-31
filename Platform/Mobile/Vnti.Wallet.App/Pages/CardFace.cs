using Microsoft.Maui.Controls.Shapes;

namespace Vnti.Wallet.App.Pages;

/// <summary>
/// The traveller's issued card (ADR-096, ADR-098), the same as on the portal, in ID-1 proportions (85.60 x 53.98 mm): photo,
/// flag of the nationality, name in the order of the passport, number and end on the front; the countries that approved on
/// the back, behind the round button. A card reads from the left, and its sizes follow its width, as those of a printed one.
/// </summary>
internal sealed class CardFace : ContentView
{
    private const double Proportion = 53.98 / 85.60;
    private readonly CombinedCard _card;
    private readonly IssuedCard _issued;
    private readonly bool _turns;
    private readonly Task<byte[]?> _photo;
    private double _drawn;
    private bool _back;

    /// <param name="turns">Off: only the front, for a card that is itself a link.</param>
    public CardFace(HomeApi api, CombinedCard card, IssuedCard issued, bool turns)
    {
        _card = card;
        _issued = issued;
        _turns = turns;
        _photo = PhotoAsync(api, issued.Photo);
        FlowDirection = FlowDirection.LeftToRight;
        // The room is kept from the start, so the page below does not jump when the card is drawn.
        HeightRequest = 210;
        SizeChanged += (_, _) =>
        {
            if (Width > 0 && Math.Abs(Width - _drawn) > 1)
            {
                _drawn = Width;
                HeightRequest = Width * Proportion;
                Draw();
            }
        };
    }

    private void Draw()
    {
        var unit = _drawn / 100;
        var face = new Grid { Children = { new Image { Source = "card_background.png", Aspect = Aspect.AspectFill }, _back ? Back(unit) : Front(unit) } };
        if (_turns)
        {
            face.Children.Add(Turn(unit));
        }

        Content = new Border
        {
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 5 * unit },
            Content = face,
            Shadow = new Shadow { Brush = Colors.Black, Opacity = 0.18f, Radius = 18, Offset = new Point(0, 8) },
        };
    }

    private Grid Front(double unit)
    {
        var holder = $"{_card.GivenNames} {_card.Surname}".Trim().ToUpperInvariant();
        var country = Countries.Find(_card.Nationality);
        var nationality = new Grid { ColumnDefinitions = [new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star)], ColumnSpacing = 2.5 * unit, Margin = new Thickness(0, 2.5 * unit, 0, 0) };
        if (country is not null)
        {
            nationality.Add(new Border
            {
                Stroke = Colors.White.WithAlpha(0.7f),
                StrokeThickness = 1,
                StrokeShape = new RoundRectangle { CornerRadius = unit },
                HeightRequest = 8 * unit,
                WidthRequest = 8 * unit * 4 / 3,
                Content = new Image { Source = ImageSource.FromResource($"flags/{country.Alpha2.ToLowerInvariant()}.png", typeof(CardFace).Assembly), Aspect = Aspect.Fill },
            }, 0, 0);
        }

        nationality.Add(Text(Countries.Name(_card.Nationality), 4.2 * unit, bold: true), 1, 0);
        var name = Text(holder, (holder.Length > 34 ? 4.4 : 5.4) * unit, bold: true);
        name.MaxLines = 3;
        name.LineBreakMode = LineBreakMode.WordWrap;
        var number = Text(_issued.CardNumber, 4.4 * unit);
        number.FontFamily = "monospace";
        number.LineBreakMode = LineBreakMode.NoWrap;
        var words = new Grid { RowDefinitions = [new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto)] };
        words.Add(Text(L.T("card.issued.name"), 4.2 * unit, bold: true), 0, 0);
        words.Add(nationality, 0, 1);
        name.VerticalOptions = LayoutOptions.End;
        words.Add(name, 0, 2);
        number.Margin = new Thickness(0, 1.5 * unit, 0, 0);
        words.Add(number, 0, 3);
        var until = Text(L.T("applications.validUntil", ("when", L.EndDate(_issued.ValidUntil))), 3.6 * unit);
        until.Margin = new Thickness(0, unit, 0, 0);
        words.Add(until, 0, 4);

        var columns = new Grid { Padding = 5 * unit, ColumnSpacing = 4 * unit, ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)] };
        columns.Add(words, 0, 0);
        columns.Add(Photo(unit), 1, 0);
        return columns;
    }

    private Grid Back(double unit)
    {
        var lines = new VerticalStackLayout();
        foreach (var d in _card.Destinations)
        {
            var line = new Grid { ColumnSpacing = 2 * unit, Padding = new Thickness(0, 1.8 * unit), ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Auto)] };
            line.Add(Text(Countries.Name(d.Destination), 4 * unit, bold: true), 0, 0);
            if (d.FastTrack)
            {
                var fast = Text(L.T("card.fastTrack"), 3.2 * unit, bold: true);
                fast.TextColor = Ui.Color("BrandNavy", Colors.Navy);
                line.Add(new Border { StrokeThickness = 0, Padding = new Thickness(2 * unit, 0.4 * unit), BackgroundColor = Colors.White.WithAlpha(0.9f), StrokeShape = new RoundRectangle { CornerRadius = 999 }, VerticalOptions = LayoutOptions.Center, Content = fast }, 1, 0);
            }

            line.Add(Text(d.ValidUntil is { } until ? L.EndDate(until) : string.Empty, 4 * unit), 2, 0);
            lines.Children.Add(line);
            lines.Children.Add(new BoxView { HeightRequest = 1, Color = Colors.White.WithAlpha(0.25f) });
        }

        if (_card.Destinations.Count == 0)
        {
            lines.Children.Add(Text(L.T("card.none"), 4 * unit));
        }

        var back = new Grid { Padding = 5 * unit, RowDefinitions = [new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto)] };
        back.Add(Text(L.T("card.approved"), 4.2 * unit, bold: true), 0, 0);
        back.Add(new ScrollView { Content = lines }, 0, 1);
        if (_card.DocumentNumberMasked is { } passport)
        {
            var number = Text($"{L.T("card.passport")} {passport}", 3.6 * unit);
            // Beside the round button.
            number.Margin = new Thickness(0, 1.5 * unit, 52, 0);
            number.MinimumHeightRequest = 40;
            number.VerticalTextAlignment = TextAlignment.End;
            back.Add(number, 0, 2);
        }

        return back;
    }

    private Border Turn(double unit)
    {
        var picture = new Grid { InputTransparent = true };
        foreach (var line in (string[])["M4,11 C4.6,7.2 7.9,4.5 12,4.5 C15,4.5 17.6,6 19,8.3", "M19.5,4 L19.5,8.5 L15,8.5", "M20,13 C19.4,16.8 16.1,19.5 12,19.5 C9,19.5 6.4,18 5,15.7", "M4.5,20 L4.5,15.5 L9,15.5"])
        {
            var drawn = Icon.Line(line);
            drawn.Stroke = Colors.White;
            picture.Children.Add(drawn);
        }

        var turn = new Border
        {
            WidthRequest = 48,
            HeightRequest = 48,
            Margin = 3.5 * unit,
            Stroke = Colors.White.WithAlpha(0.5f),
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 24 },
            BackgroundColor = Colors.White.WithAlpha(0.15f),
            HorizontalOptions = LayoutOptions.End,
            VerticalOptions = LayoutOptions.End,
            Content = picture,
        };
        SemanticProperties.SetDescription(turn, L.T("card.turn"));
        var turning = false;
        return turn.Tapped(async () =>
        {
            if (turning)
            {
                return;
            }

            turning = true;
            await this.RotateYToAsync(90, 180, Easing.CubicIn);
            _back = !_back;
            Draw();
            RotationY = -90;
            await this.RotateYToAsync(0, 220, Easing.CubicOut);
            SemanticScreenReader.Announce(L.T(_back ? "card.approved" : "card.issued.name"));
        });
    }

    private static Label Text(string text, double size, bool bold = false) => new()
    {
        Text = text,
        FontSize = size,
        FontAutoScalingEnabled = false,
        FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None,
        TextColor = Colors.White,
        LineBreakMode = LineBreakMode.TailTruncation,
        VerticalOptions = LayoutOptions.Center,
    };

    /// <summary>The photo, loaded after the card; a card whose photo cannot be loaded now is shown without it.</summary>
    private Border Photo(double unit)
    {
        var picture = new Image { Aspect = Aspect.AspectFill };
        SemanticProperties.SetDescription(picture, L.T("card.photo"));
        var frame = new Border
        {
            WidthRequest = 24 * unit,
            HeightRequest = 32 * unit,
            StrokeThickness = 2,
            Stroke = Colors.White.WithAlpha(0.7f),
            StrokeShape = new RoundRectangle { CornerRadius = 2.5 * unit },
            VerticalOptions = LayoutOptions.Start,
            IsVisible = false,
            Content = picture,
        };
        _ = ShowAsync();
        return frame;

        async Task ShowAsync()
        {
            if (await _photo is { } bytes)
            {
                picture.Source = ImageSource.FromStream(() => new MemoryStream(bytes));
                frame.IsVisible = true;
            }
        }
    }

    private static async Task<byte[]?> PhotoAsync(HomeApi api, string? kind)
    {
        try
        {
            return kind is null ? null : await api.PhotoAsync(kind, CancellationToken.None, quiet: true);
        }
        catch (Exception e) when (e is HttpRequestException or HomeException or TaskCanceledException)
        {
            return null;
        }
    }
}
