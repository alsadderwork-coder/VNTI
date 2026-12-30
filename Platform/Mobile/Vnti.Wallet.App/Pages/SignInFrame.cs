using Microsoft.Maui.Controls.Shapes;

namespace Vnti.Wallet.App.Pages;

/// <summary>
/// The frame of the sign-in, registration and unlock pages (ADR-096, the design Ahmad chose on 30 December 2026): the colour of
/// the country that keeps the profile with its name and the page's title, and the form on a plain sheet under the flag's line.
/// </summary>
internal static class SignInFrame
{
    public const string Mail = "M3,5 L21,5 L21,19 L3,19 Z M3,7 L12,13 L21,7";
    public const string Lock = "M5,11 L19,11 L19,20 L5,20 Z M8,11 L8,8 C8,5.5 9.8,4 12,4 C14.2,4 16,5.5 16,8 L16,11";
    public const string Person = "M8,8 C8,5.8 9.8,4 12,4 C14.2,4 16,5.8 16,8 C16,10.2 14.2,12 12,12 C9.8,12 8,10.2 8,8 Z M5,20 C5,16.7 8,15 12,15 C16,15 19,16.7 19,20";
    private static readonly string[] Finger =
    [
        "M12,11 L12,14 C12,16.2 11.5,18.3 10.5,20",
        "M8,19.5 C8.7,17.9 9,16 9,14 L9,11 C9,9.3 10.3,8 12,8 C13.7,8 15,9.3 15,11 L15,13.5 C15,15.9 14.6,18.2 13.8,20.3",
        "M5,17 C5.7,15.7 6,14 6,12.3 L6,11 C6,7.7 8.7,5 12,5 C15.3,5 18,7.7 18,11 L18,13 C18,14.7 17.9,16.4 17.5,18",
        "M3.5,13 L3.5,11 C3.5,6.3 7.3,2.5 12,2.5 C13.8,2.5 15.5,3.1 17,4.1",
    ];

    /// <param name="change">The way to another country, where the page offers it.</param>
    /// <param name="sheet">What stands on the sheet, from its top.</param>
    public static void Apply(ContentPage page, string title, string lead, Func<Task>? change, params IView[] sheet)
    {
        NavigationPage.SetHasNavigationBar(page, false);
        page.Title = title;
        page.Themed(VisualElement.BackgroundColorProperty, "Surface");
        var brand = White(new Label { FontSize = 17, FontAttributes = FontAttributes.Bold, VerticalOptions = LayoutOptions.Center, LineBreakMode = LineBreakMode.TailTruncation });
        brand.SetDynamicResource(Label.TextProperty, "BrandTitle");
        var top = new Grid { ColumnSpacing = 10, ColumnDefinitions = [new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)] };
        top.Add(new Image { Source = "vnti_mark.png", HeightRequest = 40, WidthRequest = 40, VerticalOptions = LayoutOptions.Center }, 0, 0);
        top.Add(brand, 1, 0);
        if (change is not null)
        {
            var button = Ui.Pressed(new Button { Text = L.T("login.changeCountry"), FontSize = 14, BackgroundColor = Colors.Transparent, BorderWidth = 1, CornerRadius = 24, Padding = new Thickness(14, 8), VerticalOptions = LayoutOptions.Center }, change);
            button.SetDynamicResource(Button.TextColorProperty, "OnPrimary");
            button.SetDynamicResource(Button.BorderColorProperty, "OnPrimary");
            top.Add(button, 2, 0);
        }

        var heading = White(new Label { Text = title, FontSize = 28, FontAttributes = FontAttributes.Bold });
        SemanticProperties.SetHeadingLevel(heading, SemanticHeadingLevel.Level1);
        var words = new VerticalStackLayout { Spacing = 4, Padding = new Thickness(20, 52, 20, 44), Children = { top, new BoxView { HeightRequest = 14, Color = Colors.Transparent }, heading, White(new Label { Text = lead, FontSize = 14 }) } };
        var mark = new BrandMark(300, tile: false) { Opacity = 0.16, HorizontalOptions = LayoutOptions.End, VerticalOptions = LayoutOptions.Start, Margin = new Thickness(0, -30, -60, 0) };
        // The faint mark reaches over the edge and must not make the header taller.
        var header = new Grid { IsClippedToBounds = true, Children = { new AbsoluteLayout { InputTransparent = true, Children = { Fill(mark) } }, words } };
        header.SetDynamicResource(VisualElement.BackgroundColorProperty, "Primary");

        var form = new VerticalStackLayout { Spacing = 14, Padding = new Thickness(20, 20, 20, 32) };
        foreach (var view in sheet)
        {
            form.Children.Add(view);
        }

        var paper = new Border { StrokeThickness = 0, Margin = new Thickness(0, -24, 0, 0), StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(24, 24, 0, 0) }, Content = new Grid { Children = { form, Ui.Ribbon() } } }
            .Themed(VisualElement.BackgroundColorProperty, "Surface");
        page.Content = new Grid
        {
            // The colour goes behind the phone's own bar; the form keeps clear of the keyboard.
            SafeAreaEdges = new SafeAreaEdges(SafeAreaRegions.All, SafeAreaRegions.None, SafeAreaRegions.All, SafeAreaRegions.All),
            Children = { new ScrollView { SafeAreaEdges = SafeAreaEdges.None, Content = new VerticalStackLayout { Children = { header, paper } } } },
        };
    }

    /// <summary>The picture of a fingerprint.</summary>
    public static Grid Fingerprint(double size, string tone)
    {
        var picture = new Grid { WidthRequest = 24, HeightRequest = 24, Scale = size / 24, InputTransparent = true, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center };
        foreach (var line in Finger)
        {
            var stroke = Icon.Line(line, tone);
            stroke.StrokeThickness = 1.7;
            // Each line starts elsewhere; drawn from the corner of the field they stand as in the picture.
            stroke.HorizontalOptions = LayoutOptions.Start;
            stroke.VerticalOptions = LayoutOptions.Start;
            picture.Children.Add(stroke);
        }

        AutomationProperties.SetIsInAccessibleTree(picture, false);
        return picture;
    }

    private static BrandMark Fill(BrandMark mark)
    {
        AbsoluteLayout.SetLayoutBounds(mark, new Rect(1, 0, 300, 300));
        AbsoluteLayout.SetLayoutFlags(mark, Microsoft.Maui.Layouts.AbsoluteLayoutFlags.XProportional);
        return mark;
    }

    private static Label White(Label label)
    {
        label.SetDynamicResource(Label.TextColorProperty, "OnPrimary");
        return label;
    }
}

/// <summary>An input in a box with a picture of what it takes at its beginning.</summary>
internal sealed class IconBox : Grid
{
    public IconBox(string picture, Entry entry)
        : this(picture, entry, entry)
    {
    }

    public IconBox(string picture, PasswordBox password)
        : this(picture, password.Entry, password)
    {
    }

    private IconBox(string picture, Entry entry, View input)
    {
        Entry = entry;
        ColumnDefinitions = [new ColumnDefinition(new GridLength(40)), new ColumnDefinition(GridLength.Star)];
        MinimumHeightRequest = 50;
        var frame = new Border { StrokeThickness = 1, StrokeShape = new RoundRectangle { CornerRadius = 12 }, BackgroundColor = Colors.Transparent, InputTransparent = true }.Themed(Border.StrokeProperty, "Muted");
        entry.Focused += (_, _) => frame.StrokeThickness = 2;
        entry.Unfocused += (_, _) => frame.StrokeThickness = 1;
#if ANDROID
        // The box is the frame, so Android's own line under the text goes.
        entry.HandlerChanged += (_, _) => (entry.Handler?.PlatformView as global::Android.Widget.EditText)?.Background = null;
#endif
        this.Add(frame);
        SetColumnSpan((BindableObject)frame, 2);
        var icon = Icon.Line(picture);
        icon.StrokeThickness = 1.7;
        icon.HorizontalOptions = LayoutOptions.End;
        this.Add(icon, 0, 0);
        this.Add(input, 1, 0);
    }

    public Entry Entry { get; }
}
