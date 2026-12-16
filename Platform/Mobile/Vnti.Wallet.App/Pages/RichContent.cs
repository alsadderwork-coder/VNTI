using System.Globalization;
using System.Text.Json;
using Microsoft.Maui.Controls.Shapes;
using Vnti.Wallet.Core.Content;

namespace Vnti.Wallet.App.Pages;

/// <summary>
/// Draws a destination's service content with native labels (ADR-040): no web view and no HTML. Links open in the
/// system browser only when they are https or mailto. Right-to-left content is laid out right to left.
/// </summary>
internal static class RichContent
{
    /// <summary>The reader's language, from the device.</summary>
    public static string Language => RichBlocks.DeviceLanguage(CultureInfo.CurrentUICulture);

    public static string Text(Dictionary<string, string>? values, string? defaultLanguage, string fallback = "") =>
        RichBlocks.Pick(values, Language, defaultLanguage) ?? fallback;

    /// <summary>The language the content actually shows in, so its direction can follow it.</summary>
    public static string? ShownLanguage<T>(Dictionary<string, T>? values, string? defaultLanguage)
    {
        if (values is null || values.Count == 0)
        {
            return null;
        }

        var picked = RichBlocks.Pick(values.ToDictionary(v => v.Key, v => v.Key), Language, defaultLanguage);
        return picked;
    }

    public static View? Section(string title, Dictionary<string, JsonElement>? doc, string? defaultLanguage)
    {
        if (doc is null || doc.Count == 0)
        {
            return null;
        }

        var language = ShownLanguage(doc, defaultLanguage);
        var body = View(RichBlocks.Pick(doc, Language, defaultLanguage), language);
        return Ui.Card(new Label { Text = title, FontAttributes = FontAttributes.Bold, FontSize = 16, Style = Ui.Style("SectionTitle") }, body);
    }

    public static View View(JsonElement doc, string? language)
    {
        var stack = new VerticalStackLayout { Spacing = 8, FlowDirection = RichBlocks.IsRightToLeft(language) ? FlowDirection.RightToLeft : FlowDirection.LeftToRight };
        foreach (var block in RichBlocks.From(doc))
        {
            stack.Children.Add(Block(block));
        }

        return stack;
    }

    private static View Block(RichBlock block)
    {
        switch (block.Kind)
        {
            case RichBlockKind.Rule:
                return new BoxView { HeightRequest = 1, Color = Ui.Color("Outline", Colors.LightGray), Margin = new Thickness(0, 4) };
            case RichBlockKind.ListItem:
                var grid = new Grid { ColumnDefinitions = [new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star)], ColumnSpacing = 8, Margin = new Thickness(16 * block.Level, 0, 0, 0) };
                grid.Add(new Label { Text = block.Marker ?? " ", MinimumWidthRequest = 18 }, 0, 0);
                grid.Add(Paragraph(block), 1, 0);
                return grid;
            case RichBlockKind.Quote:
                return new Border
                {
                    StrokeThickness = 0,
                    Padding = new Thickness(12, 6),
                    BackgroundColor = Ui.Color("SurfaceVariant", Color.FromArgb("#EEF3F4")),
                    StrokeShape = new RoundRectangle { CornerRadius = 6 },
                    Content = Paragraph(block),
                };
            default:
                return Paragraph(block);
        }
    }

    private static Label Paragraph(RichBlock block)
    {
        var text = new FormattedString();
        foreach (var span in block.Spans)
        {
            var s = new Span
            {
                Text = span.Text,
                FontAttributes = (span.Bold ? FontAttributes.Bold : FontAttributes.None) | (span.Italic ? FontAttributes.Italic : FontAttributes.None),
                TextDecorations = (span.Underline || span.Link is not null ? TextDecorations.Underline : TextDecorations.None) | (span.Strike ? TextDecorations.Strikethrough : TextDecorations.None),
            };
            if (span.Link is { } link)
            {
                s.TextColor = Ui.Color("Primary", Colors.DarkBlue);
                var tap = new TapGestureRecognizer();
                tap.Tapped += async (_, _) => await Launcher.Default.OpenAsync(new Uri(link));
                s.GestureRecognizers.Add(tap);
            }

            text.Spans.Add(s);
        }

        var label = new Label { FormattedText = text, LineBreakMode = LineBreakMode.WordWrap };
        if (block.Kind == RichBlockKind.Heading)
        {
            label.FontAttributes = FontAttributes.Bold;
            label.FontSize = block.Level switch { 2 => 18, 3 => 16, _ => 15 };
        }

        label.HorizontalTextAlignment = block.Align switch
        {
            "center" => TextAlignment.Center,
            "right" => TextAlignment.End,
            _ => TextAlignment.Start,
        };
        return label;
    }
}
