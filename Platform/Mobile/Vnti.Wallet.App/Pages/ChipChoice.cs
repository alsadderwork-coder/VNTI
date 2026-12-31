using Microsoft.Maui.Controls.Shapes;

namespace Vnti.Wallet.App.Pages;

/// <summary>A drawn passport cover of no country, with or without the chip symbol of ICAO Doc 9303.</summary>
internal static class PassportArt
{
    /// <summary>The symbol: a rectangle halved by a line, with a circle in its middle.</summary>
    private const string Symbol = "M2,2 L34,2 L34,20 L2,20 Z M2,11 L12.5,11 M23.5,11 L34,11 M12.5,11 A5.5,5.5 0 1 1 23.5,11 A5.5,5.5 0 1 1 12.5,11 Z";

    public static Microsoft.Maui.Controls.Shapes.Path ChipSymbol(Color colour, double width = 36) => new Microsoft.Maui.Controls.Shapes.Path
    {
        Data = (Geometry)new PathGeometryConverter().ConvertFromInvariantString(Symbol)!,
        Aspect = Stretch.Uniform,
        WidthRequest = width,
        HeightRequest = width * 22 / 36,
        StrokeThickness = width / 16,
        Stroke = colour,
        InputTransparent = true,
        HorizontalOptions = LayoutOptions.Center,
        VerticalOptions = LayoutOptions.Center,
    };

    /// <summary>What is printed on the cover.</summary>
    public static VerticalStackLayout Print(bool symbol, double size = 1)
    {
        var gold = Ui.Color("BrandGold", Colors.Gold);
        var print = new VerticalStackLayout
        {
            Spacing = 16 * size,
            VerticalOptions = LayoutOptions.Center,
            InputTransparent = true,
            Children =
            {
                new Label { Text = "PASSPORT", FontSize = 13 * size, FontAutoScalingEnabled = false, CharacterSpacing = 2 * size, FontAttributes = FontAttributes.Bold, TextColor = gold, HorizontalTextAlignment = TextAlignment.Center },
                new Ellipse { WidthRequest = 46 * size, HeightRequest = 46 * size, Stroke = gold, StrokeThickness = 2, HorizontalOptions = LayoutOptions.Center },
            },
        };
        var mark = ChipSymbol(gold, 34 * size);
        // Both covers are the same size: only the symbol is missing on one.
        mark.Opacity = symbol ? 1 : 0;
        print.Children.Add(mark);
        return print;
    }

    /// <summary>The page with the photo and the two printed lines, of nobody.</summary>
    /// <param name="marked">Marks the two lines, where the three details are.</param>
    public static Border PhotoPage(double size = 1, bool marked = false)
    {
        static BoxView Bar(double width, double height, string tone) => new BoxView { WidthRequest = width, HeightRequest = height, CornerRadius = 3, HorizontalOptions = LayoutOptions.Start }.Themed(BoxView.ColorProperty, tone);
        var top = new HorizontalStackLayout
        {
            Spacing = 12 * size,
            Children =
            {
                Bar(40 * size, 52 * size, "Muted"),
                new VerticalStackLayout { Spacing = 7 * size, VerticalOptions = LayoutOptions.Center, Children = { Bar(52 * size, 5 * size, "Outline"), Bar(70 * size, 5 * size, "Outline"), Bar(60 * size, 5 * size, "Outline"), Bar(40 * size, 5 * size, "Outline") } },
            },
        };
        static Label Line(string text, double size) => new Label { Text = text, FontFamily = "monospace", FontSize = 6.6 * size, FontAutoScalingEnabled = false, LineBreakMode = LineBreakMode.NoWrap }.Themed(Label.TextColorProperty, "OnSurface");
        var lines = new Border
        {
            StrokeThickness = marked ? 2 : 0,
            Stroke = Ui.Color("BrandGold", Colors.Gold),
            Padding = new Thickness(4 * size),
            StrokeShape = new RoundRectangle { CornerRadius = 5 },
            Content = new VerticalStackLayout { Spacing = 2 * size, Children = { Line("P<UTOTRAVELLER<<SAMPLE<<<<<<<<<<", size), Line("X12345678<UTO9001011<3001012<<<<", size) } },
        }.Themed(VisualElement.BackgroundColorProperty, marked ? "WarningSubtle" : "Surface");
        return new Border
        {
            WidthRequest = 176 * size,
            HeightRequest = 126 * size,
            Padding = new Thickness(10 * size),
            StrokeThickness = 1,
            InputTransparent = true,
            FlowDirection = FlowDirection.LeftToRight,
            StrokeShape = new RoundRectangle { CornerRadius = 8 },
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Center,
            Content = new VerticalStackLayout { Spacing = 10 * size, VerticalOptions = LayoutOptions.Center, Children = { top, lines } },
        }.Themed(VisualElement.BackgroundColorProperty, "Surface").Themed(Border.StrokeProperty, "Muted");
    }

    public static Border Cover(View print, double size = 1) => new()
    {
        WidthRequest = 126 * size,
        HeightRequest = 176 * size,
        StrokeThickness = 0,
        InputTransparent = true,
        BackgroundColor = Ui.Color("BrandNavy", Colors.Navy),
        StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(4, 12, 4, 12) },
        HorizontalOptions = LayoutOptions.Center,
        VerticalOptions = LayoutOptions.Center,
        Content = print,
    };
}

/// <summary>
/// Whether the passport has a chip, asked with two pictures of a cover instead of a list (ADR-089): the traveller compares
/// them with the passport in their hand. "I'm not sure" goes the way of the chip, because a chip that cannot be read leads to
/// the picture of the page anyway.
/// </summary>
internal sealed class ChipChoice : VerticalStackLayout
{
    public const string Yes = "yes";
    public const string No = "no";
    public const string Unsure = "unsure";

    private readonly List<(string Value, string Words, Border Card, View Tick)> _cards = [];

    public ChipChoice(string? value)
    {
        Spacing = 10;
        var look = new Grid { ColumnDefinitions = [new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star)], ColumnSpacing = 12 };
        look.Add(PassportArt.ChipSymbol(Colors.Gray, 56).Themed(Shape.StrokeProperty, "OnSurface"), 0, 0);
        look.Add(Ui.Note(L.T("profile.passport.chipHelp")), 1, 0);
        var pair = new Grid { ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star)], ColumnSpacing = 12 };
        pair.Add(Card(Yes, "profile.passport.chipYes", PassportArt.Cover(PassportArt.Print(symbol: true, 0.7), 0.7)), 0, 0);
        pair.Add(Card(No, "profile.passport.chipNone", PassportArt.Cover(PassportArt.Print(symbol: false, 0.7), 0.7)), 1, 0);
        Children.Add(look);
        Children.Add(pair);
        Children.Add(Card(Unsure, "profile.passport.chipUnsure", null));
        Value = value;
        Mark();
    }

    public event EventHandler? Changed;

    public string? Value { get; private set; }

    private Border Card(string value, string text, View? picture)
    {
        var words = L.T(text);
        var label = new Label { Text = words, FontSize = 15, FontAttributes = picture is null ? FontAttributes.None : FontAttributes.Bold, HorizontalTextAlignment = TextAlignment.Center, InputTransparent = true };
        // A tick as well as a border, so the choice does not depend on seeing a colour.
        var tick = Icon.Line("M5,12 L10,17 L19,7", "Primary");
        tick.HorizontalOptions = LayoutOptions.End;
        tick.VerticalOptions = LayoutOptions.Start;
        var content = new Grid { Children = { new VerticalStackLayout { Spacing = 8, Padding = new Thickness(0, 4), InputTransparent = true, Children = { label } }, tick } };
        if (picture is not null)
        {
            ((VerticalStackLayout)content.Children[0]).Children.Insert(0, picture);
        }

        var card = new Border { Padding = 10, MinimumHeightRequest = 48, StrokeThickness = 2, StrokeShape = new RoundRectangle { CornerRadius = 12 }, Content = content }.Themed(VisualElement.BackgroundColorProperty, "Surface");
        _cards.Add((value, words, card, tick));
        return card.Tapped(() =>
        {
            if (Value != value)
            {
                Value = value;
                Mark();
                Changed?.Invoke(this, EventArgs.Empty);
            }

            return Task.CompletedTask;
        });
    }

    private void Mark()
    {
        foreach (var (value, words, card, tick) in _cards)
        {
            var chosen = value == Value;
            card.Themed(Border.StrokeProperty, chosen ? "Primary" : "Outline");
            tick.IsVisible = chosen;
            SemanticProperties.SetDescription(card, chosen ? L.T("app.a11y.chosen", ("label", words)) : words);
        }
    }
}
