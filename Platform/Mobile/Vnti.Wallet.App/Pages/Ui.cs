using Microsoft.Maui.Controls.Shapes;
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
        else if (view is Element element)
        {
            // A colour of the country (CountryLook) has one value at a time.
            element.SetDynamicResource(property, name);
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

        var hero = new Border { StrokeThickness = 0, Padding = new Thickness(20, 22), StrokeShape = new RoundRectangle { CornerRadius = 20 }, Content = stack };
        hero.SetDynamicResource(VisualElement.BackgroundProperty, "Panel");
        return hero;
    }

    /// <summary>A small rounded fact or status label.</summary>
    public static Border Chip(string text, string tone = "Chip")
    {
        var (bg, fg) = tone switch
        {
            "Success" => ("SuccessSubtle", "Success"),
            "Warning" => ("WarningSubtle", "Warning"),
            "Danger" => ("WarningSubtle", "Danger"),
            "Primary" => ("Primary", "OnPrimary"),
            "Muted" => ("SurfaceVariant", "Muted"),
            _ => ("ChipBackground", "ChipText"),
        };
        return new Border
        {
            StrokeThickness = 0,
            Padding = new Thickness(10, 5),
            Margin = new Thickness(0, 0, 6, 6),
            StrokeShape = new RoundRectangle { CornerRadius = 999 },
            Content = new Label { Text = text, FontSize = 12, FontAttributes = FontAttributes.Bold, HorizontalTextAlignment = TextAlignment.Center, VerticalTextAlignment = TextAlignment.Center }.Themed(Label.TextColorProperty, fg),
        }.Themed(VisualElement.BackgroundColorProperty, bg);
    }

    /// <summary>Chips side by side, on as many lines as they need.</summary>
    public static FlexLayout Chips(params IEnumerable<Border> chips)
    {
        var row = new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap, JustifyContent = Microsoft.Maui.Layouts.FlexJustify.Start };
        foreach (var chip in chips)
        {
            row.Children.Add(chip);
        }

        return row;
    }

    /// <summary>The name of a file with what can be done with it, as pictures at the end of the line.</summary>
    public static Grid FileLine(string name, params View[] actions)
    {
        var line = new Grid { ColumnDefinitions = [new ColumnDefinition(GridLength.Star), .. actions.Select(_ => new ColumnDefinition(GridLength.Auto))], MinimumHeightRequest = 48 };
        line.Add(new Label { Text = name, FontSize = 14, LineBreakMode = LineBreakMode.MiddleTruncation, VerticalOptions = LayoutOptions.Center }, 0, 0);
        for (var i = 0; i < actions.Length; i++)
        {
            line.Add(actions[i], i + 1, 0);
        }

        return line;
    }

    /// <summary>Runs an action when any part of the view is tapped.</summary>
    public static T Tapped<T>(this T view, Func<Task> run)
        where T : View
    {
        var tap = new TapGestureRecognizer();
        tap.Tapped += async (_, _) => await run();
        view.GestureRecognizers.Add(tap);
        return view;
    }

    /// <summary>A line that opens to show more, such as a question and its answer.</summary>
    public static VerticalStackLayout Opening(string title, View more, bool open = false) =>
        Opening(new Label { Text = title, FontAttributes = FontAttributes.Bold, VerticalOptions = LayoutOptions.Center }, more, open);

    /// <param name="turned">Told whether the part is open now.</param>
    public static VerticalStackLayout Opening(View title, View more, bool open, Action<bool>? turned = null)
    {
        var arrow = new Label { Text = open ? "▴" : "▾", VerticalOptions = LayoutOptions.Center }.Themed(Label.TextColorProperty, "Muted");
        AutomationProperties.SetIsInAccessibleTree(arrow, false);
        var head = new Grid { ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)], ColumnSpacing = 8, MinimumHeightRequest = 44 };
        head.Add(title, 0, 0);
        head.Add(arrow, 1, 0);
        more.IsVisible = open;
        head.Tapped(() =>
        {
            more.IsVisible = !more.IsVisible;
            arrow.Text = more.IsVisible ? "▴" : "▾";
            turned?.Invoke(more.IsVisible);
            return Task.CompletedTask;
        });
        return new VerticalStackLayout { Spacing = 6, Children = { head, more } };
    }

    /// <summary>The tone of a status chip, the same as on the web.</summary>
    public static string ToneOf(string? status) => status switch
    {
        "Granted" or "Active" or "Approved" or "Passed" or "Verified" or "clear" or "issued" or "Delivered" => "Success",
        "PaymentRequired" or "InformationRequested" or "RequiresRelink" or "Suspended" or "actionNeeded" or "Incomplete" or "IdentityPending" or "ActionNeeded"
            or "AwaitingPayment" or "PartiallyApproved" or "DocumentReview" or "payment-required" => "Warning",
        "Refused" or "Revoked" or "NotAccepted" or "NotForwarded" or "Rejected" or "Failed" or "CorrectionRequired" or "refused" => "Danger",
        _ => "Chip",
    };

    /// <summary>A message inside a page: news, or a problem to act on.</summary>
    public static Border Notice(string? title, string? text, string tone = "Chip")
    {
        var stack = new VerticalStackLayout { Spacing = 4 };
        if (!string.IsNullOrEmpty(title))
        {
            stack.Children.Add(new Label { Text = title, FontAttributes = FontAttributes.Bold, FontSize = 15 }.Themed(Label.TextColorProperty, tone switch { "Danger" => "Danger", "Warning" => "Warning", "Success" => "Success", _ => "OnSurface" }));
        }

        if (!string.IsNullOrEmpty(text))
        {
            stack.Children.Add(new Label { Text = text, FontSize = 14 }.Themed(Label.TextColorProperty, "OnSurface"));
        }

        return new Border { StrokeThickness = 0, Padding = new Thickness(14, 12), StrokeShape = new RoundRectangle { CornerRadius = 12 }, Content = stack }
            .Themed(VisualElement.BackgroundColorProperty, tone switch { "Success" => "SuccessSubtle", "Warning" or "Danger" => "WarningSubtle", _ => "SurfaceVariant" });
    }

    /// <summary>A short confirmation that goes away by itself.</summary>
    public static void Toast(string text)
    {
#if ANDROID
        Android.Widget.Toast.MakeText(Android.App.Application.Context, text, Android.Widget.ToastLength.Long)?.Show();
#endif
        SemanticScreenReader.Announce(text);
    }

    /// <summary>A tick box with its words beside it; a tap on the words ticks it too.</summary>
    public static Grid Tick(CheckBox box, View words)
    {
        var row = new Grid { ColumnDefinitions = [new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star)], ColumnSpacing = 6 };
        box.VerticalOptions = LayoutOptions.Start;
        words.VerticalOptions = LayoutOptions.Center;
        row.Add(box, 0, 0);
        row.Add(words, 1, 0);
        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) => box.IsChecked = box.IsEnabled ? !box.IsChecked : box.IsChecked;
        words.GestureRecognizers.Add(tap);
        return row;
    }

    public static Grid Tick(CheckBox box, string words) => Tick(box, new Label { Text = words, FontSize = 14 });

    /// <summary>A label and a longer value under it.</summary>
    public static VerticalStackLayout Fact(string label, string value) =>
        new() { Spacing = 1, Children = { Note(label), new Label { Text = value, FontSize = 15 } } };

    private static readonly HashSet<Page> Over = [];
    private static int _over;

    /// <summary>A page over the app is open. The page under it "appears" again when it closes, and must not load itself anew: that would empty its form.</summary>
    public static bool IsCovered => _over > 0;

    /// <summary>The window shows a new root: whatever was open over the earlier one went with it.</summary>
    public static void Uncovered()
    {
        Over.Clear();
        _over = 0;
    }

    /// <summary>Shows a page over the app, with its own title bar, in the reading direction of the language.</summary>
    public static Task OpenOverAsync(INavigation navigation, Page page)
    {
        Over.Add(page);
        _over++;
        return navigation.PushModalAsync(new NavigationPage(page) { FlowDirection = L.Direction });
    }

    /// <summary>
    /// Closes a page opened with <see cref="OpenOverAsync"/>, once: a second press on Close, or a payment page that reports its
    /// return twice, finds it closing already. Asking the framework again would close the page below it, or end the app.
    /// </summary>
    public static async Task CloseOverAsync(Page page)
    {
        if (!Over.Remove(page))
        {
            return;
        }

        try
        {
            await page.Navigation.PopModalAsync();
        }
        finally
        {
            _over = Math.Max(0, _over - 1);
        }
    }

    public static Button Link(string text, Func<Task> run) => Pressed(new Button { Text = text, Style = Style("LinkButton"), HorizontalOptions = LayoutOptions.Center }, run);

    /// <summary>A button that runs an action once at a time.</summary>
    public static Button Pressed(Button button, Func<Task> run)
    {
        button.Clicked += async (_, _) =>
        {
            button.IsEnabled = false;
            try
            {
                await run();
            }
            finally
            {
                button.IsEnabled = true;
            }
        };
        return button;
    }

    /// <summary>The question every bin icon asks before it removes something (ADR-098).</summary>
    public static Task<bool> RemovesAsync(Page page, string ask) => page.DisplayAlertAsync(L.T(ask), null, L.T("ui.remove"), L.T("ui.keep"));

    /// <summary>A title with a bin at the end of its line.</summary>
    public static Grid TitleWithIcon(View title, Icon icon)
    {
        var line = new Grid { ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)], ColumnSpacing = 8, MinimumHeightRequest = 48 };
        title.VerticalOptions = LayoutOptions.Center;
        line.Add(title, 0, 0);
        line.Add(icon, 1, 0);
        return line;
    }

    /// <summary>A card header: a bold title with a status chip at the end.</summary>
    public static Grid TitleWithChip(string title, string chip, string tone)
    {
        var grid = new Grid { ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)], ColumnSpacing = 8 };
        grid.Add(new Label { Text = title, FontAttributes = FontAttributes.Bold, FontSize = 16, VerticalOptions = LayoutOptions.Center }, 0, 0);
        var label = Chip(chip, tone);
        label.Margin = 0;
        label.VerticalOptions = LayoutOptions.Center;
        grid.Add(label, 1, 0);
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

    /// <summary>A scrolling page. The grid keeps it clear of the system bars and of the keyboard.</summary>
    public static View Page(params IView[] children) =>
        new Grid { SafeAreaEdges = SafeAreaEdges.All, Children = { new ScrollView { Content = Stack(children) }, Ribbon() } };

    /// <summary>A scrolling page without the country's header, for one shown over the app.</summary>
    public static View Plain(params IView[] children)
    {
        var stack = new VerticalStackLayout { Padding = new Thickness(20, 12, 20, 28), Spacing = 14 };
        foreach (var child in children)
        {
            stack.Children.Add(child);
        }

        return new Grid { SafeAreaEdges = SafeAreaEdges.All, Children = { new ScrollView { Content = stack }, Ribbon() } };
    }

    /// <summary>A thin line in the flag colours of the country, along the top of a page (ADR-077). Decorative.</summary>
    public static ContentView Ribbon()
    {
        var ribbon = new ContentView { HeightRequest = 4, VerticalOptions = LayoutOptions.Start, InputTransparent = true };
        ribbon.SetDynamicResource(VisualElement.BackgroundProperty, "FlagRibbon");
        AutomationProperties.SetIsInAccessibleTree(ribbon, false);
        return ribbon;
    }

    /// <summary>The selected country's own title over every page, as in the header of its portal (ADR-081).</summary>
    public static HorizontalStackLayout CountryHeader()
    {
        var title = new Label { FontSize = 15, FontAttributes = FontAttributes.Bold }.Themed(Label.TextColorProperty, "OnSurface");
        title.SetDynamicResource(Label.TextProperty, "BrandTitle");
        var country = new Label { Style = Caption };
        country.SetDynamicResource(Label.TextProperty, "BrandCountry");
        return new HorizontalStackLayout
        {
            Spacing = 10,
            Children =
            {
                new Image { Source = "vnti_mark.png", HeightRequest = 32, WidthRequest = 32, VerticalOptions = LayoutOptions.Center },
                new VerticalStackLayout { VerticalOptions = LayoutOptions.Center, Children = { title, country } },
            },
        };
    }

    public static VerticalStackLayout Stack(params IView[] children)
    {
        var stack = new VerticalStackLayout { Padding = new Thickness(16, 16, 16, 32), Spacing = 14 };
        if (CountryLook.HasCountry)
        {
            stack.Children.Add(CountryHeader());
        }

        foreach (var child in children)
        {
            stack.Children.Add(child);
        }

        return stack;
    }

    /// <summary>Views under each other inside a card.</summary>
    public static VerticalStackLayout Lines(IEnumerable<IView> views)
    {
        var stack = new VerticalStackLayout { Spacing = 6 };
        foreach (var view in views)
        {
            stack.Children.Add(view);
        }

        return stack;
    }

    /// <summary>Scrolls the page around a view back to its beginning.</summary>
    public static async Task ToTopAsync(Element inside)
    {
        for (Element? parent = inside; parent is not null; parent = parent.Parent)
        {
            if (parent is ScrollView scroll)
            {
                await scroll.ScrollToAsync(0, 0, animated: false);
                break;
            }
        }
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

    /// <summary>
    /// Loads what a page shows. A failure takes the page's place with the reason and Try again (FR-APP-067).
    /// </summary>
    public static async Task LoadAsync(ContentPage page, Func<Task> load)
    {
        try
        {
            await load();
            ErrorView.Uncover(page);
        }
        catch (HomeException e) when (e.Status == System.Net.HttpStatusCode.Unauthorized)
        {
            // The session ended; the app is already showing the first screen.
        }
        catch (Exception e) when (e is HomeException or HttpRequestException or System.Text.Json.JsonException or TaskCanceledException { InnerException: TimeoutException })
        {
            var (title, reason) = ErrorView.Describe(e) ?? (L.T("app.error.failed"), Accounts.Sentence(e.Message));
            ErrorView.Cover(page, new ErrorView(title, reason, L.T("app.tryAgain"), () => LoadAsync(page, load)));
        }
        catch (TaskCanceledException)
        {
        }
    }

    /// <summary>
    /// Runs an action with the button disabled; the waiting screen covers its service calls. A refusal is an alert in the
    /// traveller's words. When the service cannot be reached the error page leads back to the form as it was; it does not
    /// repeat the action by itself, because the first try may have arrived.
    /// </summary>
    public static async Task RunAsync(Page page, View? button, Func<Task> action)
    {
        if (button is not null)
        {
            button.IsEnabled = false;
        }

        try
        {
            await action();
        }
        catch (WalletException e)
        {
            await page.DisplayAlertAsync(L.T("app.notCompleted"), $"{e.Message} ({e.Code})", L.T("app.ok"));
        }
        catch (Vnti.Mrtd.ChipException)
        {
            await page.DisplayAlertAsync(L.T("profile.passport.chip"), L.T("app.chip.notRead"), L.T("app.ok"));
        }
        catch (IdentityCaptureException e)
        {
            await page.DisplayAlertAsync(L.T("app.face.title"), e.Message, L.T("app.ok"));
        }
        catch (Exception e) when (ErrorView.Describe(e) is { } problem)
        {
            if (page is ContentPage content)
            {
                var reason = e is TaskCanceledException
                    ? L.T("app.error.unknownOutcome")
                    : $"{problem.Reason} {L.T("app.error.kept")}";
                ErrorView.Cover(content, new ErrorView(problem.Title, reason, L.T("app.error.back"), () =>
                {
                    ErrorView.Uncover(content);
                    return Task.CompletedTask;
                }));
            }
            else
            {
                await page.DisplayAlertAsync(problem.Title, problem.Reason, L.T("app.ok"));
            }
        }
        catch (HomeException e)
        {
            await page.DisplayAlertAsync(L.T("app.notCompleted"), Accounts.Sentence(e.Message), L.T("app.ok"));
        }
        catch (TaskCanceledException)
        {
        }
        catch (Exception e)
        {
            // Nobody expected it: a button never closes the app (ADR-097). The kind of error goes to the phone's log.
            Console.WriteLine($"VNTI unexpected: {e.GetType().FullName}: {e.StackTrace}");
            await page.DisplayAlertAsync(L.T("app.error.failed"), L.T("app.error.unexpected"), L.T("app.ok"));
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
