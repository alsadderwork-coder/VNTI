namespace Vnti.Wallet.App.Pages;

/// <summary>
/// The front of the card: VNTI design on the card background (ADR-035, no APEC artwork), with the traveller's photo, the
/// one of the passport or else of the live check (ADR-096). A card always reads from the left. Also at the top of the profile.
/// </summary>
internal static class CardFace
{
    public static Border Of(HomeApi api, CombinedCard card, IssuedCard issued)
    {
        // Beside a photo five countries fit on one line, without one six; each further line makes the card a little taller.
        var perLine = issued.Photo is null ? 6 : 5;
        var face = new Grid { HeightRequest = 214 + (28 * ((card.Destinations.Count - 1) / perLine)), FlowDirection = FlowDirection.LeftToRight };
        face.Add(new Image { Source = "card_background.png", Aspect = Aspect.AspectFill });
        var words = new VerticalStackLayout
        {
            Spacing = 6,
            Children =
            {
                new HorizontalStackLayout { Spacing = 10, Children = { new Image { Source = "vnti_mark.png", HeightRequest = 28, WidthRequest = 28 }, new Label { Text = $"{L.T("card.issued.name")} · {issued.HomeCountry}", TextColor = Colors.White, FontAttributes = FontAttributes.Bold, FontSize = 12, VerticalOptions = LayoutOptions.Center } } },
                new Label { Text = $"{L.T("pass.title")} · {L.T("pass.subtitle")}", TextColor = Colors.White.WithAlpha(0.85f), FontSize = 13 },
                Ui.Chips(card.Destinations.Select(d => Country(d.Destination))),
                new Label { Text = $"{card.Surname}, {card.GivenNames}", TextColor = Colors.White, FontSize = 20, FontAttributes = FontAttributes.Bold, MaxLines = 2, LineBreakMode = LineBreakMode.TailTruncation },
                new Label { Text = issued.CardNumber, TextColor = Colors.White, FontFamily = "monospace", FontSize = 18, CharacterSpacing = 2 },
                new Label { Text = L.T("card.until", ("when", L.Date(issued.ValidUntil))), TextColor = Colors.White.WithAlpha(0.85f), FontSize = 13 },
            },
        };
        var columns = new Grid { Padding = new Thickness(20, 18), ColumnSpacing = 12, ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)] };
        columns.Add(words, 0, 0);
        if (issued.Photo is { } kind)
        {
            columns.Add(Photo(api, kind), 1, 0);
        }

        face.Add(columns);
        return new Border { StrokeThickness = 0, StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 18 }, Content = face, Shadow = new Shadow { Brush = Colors.Black, Opacity = 0.18f, Radius = 18, Offset = new Point(0, 8) } };
    }

    /// <summary>The photo, loaded after the card; a card whose photo cannot be loaded now is shown without it.</summary>
    private static Border Photo(HomeApi api, string kind)
    {
        var picture = new Image { WidthRequest = 72, HeightRequest = 96, Aspect = Aspect.AspectFill };
        SemanticProperties.SetDescription(picture, L.T("card.photo"));
        var frame = new Border
        {
            StrokeThickness = 2,
            Stroke = Colors.White.WithAlpha(0.7f),
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 10 },
            VerticalOptions = LayoutOptions.Start,
            IsVisible = false,
            Content = picture,
        };
        _ = ShowAsync();
        return frame;

        async Task ShowAsync()
        {
            try
            {
                var bytes = await api.PhotoAsync(kind, CancellationToken.None, quiet: true);
                picture.Source = ImageSource.FromStream(() => new MemoryStream(bytes));
                frame.IsVisible = true;
            }
            catch (Exception e) when (e is HttpRequestException or HomeException or TaskCanceledException)
            {
            }
        }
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
}
