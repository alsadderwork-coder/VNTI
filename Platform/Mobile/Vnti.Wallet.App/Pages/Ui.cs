using Microsoft.Maui.Controls.Shapes;
using Vnti.Wallet.App.Services;
using Vnti.Wallet.Core;

namespace Vnti.Wallet.App.Pages;

/// <summary>Layout helpers and design tokens shared by the pages (code-only UI; tokens in App.xaml).</summary>
internal static class Ui
{
    public static Style? Caption => Style("Caption");

    public static Style? Style(string key) => Application.Current?.Resources.TryGetValue(key, out var style) == true ? style as Style : null;

    public static bool IsDark => Application.Current?.RequestedTheme == AppTheme.Dark;

    /// <summary>A theme colour from App.xaml: <c>{name}Light</c> or <c>{name}Dark</c>, else a brand colour by its own key.</summary>
    public static Color Color(string name, Color fallback)
    {
        var resources = Application.Current?.Resources;
        if (resources is null)
        {
            return fallback;
        }

        return resources.TryGetValue(name + (IsDark ? "Dark" : "Light"), out var themed) && themed is Color c ? c
            : resources.TryGetValue(name, out var plain) && plain is Color p ? p
            : fallback;
    }

    /// <summary>Binds a colour property to a theme token so it follows a light or dark switch while the page is open.</summary>
    public static T Themed<T>(this T view, BindableProperty property, string name)
        where T : BindableObject
    {
        var resources = Application.Current?.Resources;
        if (resources is not null && resources.TryGetValue(name + "Light", out var l) && l is Color light && resources.TryGetValue(name + "Dark", out var d) && d is Color dark)
        {
            view.SetAppThemeColor(property, light, dark);
        }

        return view;
    }

    public static Brush? BrandGradient => Application.Current?.Resources.TryGetValue("BrandGradient", out var b) == true ? b as Brush : null;

    public static Label Heading(string text) => new Label { Text = text, FontSize = 22, FontAttributes = FontAttributes.Bold }.Themed(Label.TextColorProperty, "OnSurface");

    public static Label SectionTitle(string text) => new() { Text = text, Style = Style("SectionTitle") };

    public static Label Note(string text) => new() { Text = text, Style = Caption, IsVisible = !string.IsNullOrEmpty(text) };

    public static Border Card(params IView[] children)
    {
        var stack = new VerticalStackLayout { Spacing = 8 };
        foreach (var child in children)
        {
            stack.Children.Add(child);
        }

        return new Border { Style = Style("CardBorder"), StrokeShape = new RoundRectangle { CornerRadius = 16 }, Content = stack };
    }

    /// <summary>The brand header of a page: gradient panel, title, country and a short summary.</summary>
    public static Border Hero(string title, string? eyebrow, string? summary)
    {
        var stack = new VerticalStackLayout { Spacing = 6 };
        if (!string.IsNullOrEmpty(eyebrow))
        {
            stack.Children.Add(new Label { Text = eyebrow.ToUpperInvariant(), FontSize = 12, CharacterSpacing = 1.2, TextColor = Colors.White.WithAlpha(0.8f), FontAttributes = FontAttributes.Bold });
        }

        stack.Children.Add(new Label { Text = title, FontSize = 24, FontAttributes = FontAttributes.Bold, TextColor = Colors.White });
        if (!string.IsNullOrEmpty(summary))
        {
            stack.Children.Add(new Label { Text = summary, FontSize = 14, TextColor = Colors.White.WithAlpha(0.9f) });
        }

        return new Border { Background = BrandGradient, StrokeThickness = 0, Padding = new Thickness(20, 22), StrokeShape = new RoundRectangle { CornerRadius = 20 }, Content = stack };
    }

    /// <summary>A small rounded fact or status label.</summary>
    public static Border Chip(string text, string tone = "Chip")
    {
        var (bg, fg) = tone switch
        {
            "Success" => ("SuccessSubtle", "Success"),
            "Warning" => ("WarningSubtle", "Warning"),
            "Danger" => ("WarningSubtle", "Danger"),
            _ => ("ChipBackground", "ChipText"),
        };
        return new Border
        {
            StrokeThickness = 0,
            Padding = new Thickness(10, 5),
            Margin = new Thickness(0, 0, 6, 6),
            StrokeShape = new RoundRectangle { CornerRadius = 999 },
            Content = new Label { Text = text, FontSize = 12, FontAttributes = FontAttributes.Bold }.Themed(Label.TextColorProperty, fg),
        }.Themed(VisualElement.BackgroundColorProperty, bg);
    }

    /// <summary>The tone of an application or trip status chip.</summary>
    public static string ToneOf(string status) => status switch
    {
        "Granted" or "clear" or "Active" => "Success",
        "PaymentRequired" or "InformationRequested" or "RequiresRelink" or "Suspended" or "actionNeeded" or "Incomplete" => "Warning",
        "Refused" or "Revoked" or "NotAccepted" or "NotForwarded" => "Danger",
        _ => "Chip",
    };

    /// <summary>A card header: a bold title with a status chip at the end.</summary>
    public static Grid TitleWithChip(string title, string chip, string tone)
    {
        var grid = new Grid { ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)], ColumnSpacing = 8 };
        grid.Add(new Label { Text = title, FontAttributes = FontAttributes.Bold, FontSize = 16, VerticalOptions = LayoutOptions.Center }, 0, 0);
        grid.Add(Chip(chip, tone), 1, 0);
        return grid;
    }

    /// <summary>A label and a value on one line, the value at the end.</summary>
    public static Grid Row(string label, string value, bool bold = false, bool muted = false)
    {
        var grid = new Grid { ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)], ColumnSpacing = 12 };
        var left = new Label { Text = label, FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None, Style = muted ? Caption : null };
        var right = new Label { Text = value, FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None, HorizontalTextAlignment = TextAlignment.End, Style = muted ? Caption : null };
        grid.Add(left, 0, 0);
        grid.Add(right, 1, 0);
        return grid;
    }

    /// <summary>A friendly empty list: illustration, a line of text and an optional action.</summary>
    public static View Empty(string text, Button? action = null)
    {
        var stack = new VerticalStackLayout { Spacing = 12, Padding = new Thickness(0, 24), HorizontalOptions = LayoutOptions.Center };
        stack.Children.Add(new Image { Source = "empty_state.png", HeightRequest = 120, Aspect = Aspect.AspectFit });
        stack.Children.Add(new Label { Text = text, HorizontalTextAlignment = TextAlignment.Center, Style = Caption });
        if (action is not null)
        {
            stack.Children.Add(action);
        }

        return stack;
    }

    public static ScrollView Page(params IView[] children)
    {
        var stack = new VerticalStackLayout { Padding = new Thickness(16, 16, 16, 32), Spacing = 14 };
        foreach (var child in children)
        {
            stack.Children.Add(child);
        }

        return new ScrollView { Content = stack };
    }

    /// <summary>Fades and lifts a page's content in once, when it first shows.</summary>
    public static async Task EnterAsync(VisualElement content)
    {
        content.Opacity = 0;
        content.TranslationY = 12;
        await Task.WhenAll(content.FadeToAsync(1, 220, Easing.CubicOut), content.TranslateToAsync(0, 0, 260, Easing.CubicOut));
    }

    public static Entry Field(string placeholder, string? text = null, Keyboard? keyboard = null) =>
        new() { Placeholder = placeholder, Text = text, Keyboard = keyboard ?? Keyboard.Default };

    /// <summary>Runs an action with the button disabled, and shows a failure as an alert in the traveller's words.</summary>
    public static async Task RunAsync(Page page, Button? button, Func<Task> action)
    {
        if (button is not null)
        {
            button.IsEnabled = false;
        }

        try
        {
            await action();
        }
        catch (HomeException e)
        {
            await page.DisplayAlertAsync("Not completed", e.Message, "OK");
        }
        catch (WalletException e)
        {
            await page.DisplayAlertAsync("Not completed", $"{e.Message} ({e.Code})", "OK");
        }
        catch (Vnti.Mrtd.ChipException e)
        {
            await page.DisplayAlertAsync("Passport chip", e.Message, "OK");
        }
        catch (IdentityCaptureException e)
        {
            await page.DisplayAlertAsync("Face check", e.Message, "OK");
        }
        catch (HttpRequestException)
        {
            await page.DisplayAlertAsync("No connection", "VNTI could not be reached. Check the connection and try again.", "OK");
        }
        catch (TaskCanceledException)
        {
        }
        finally
        {
            if (button is not null)
            {
                button.IsEnabled = true;
            }
        }
    }
}
