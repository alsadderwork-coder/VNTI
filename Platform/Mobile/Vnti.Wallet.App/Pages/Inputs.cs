using Microsoft.Maui.Controls.Shapes;
using Vnti.Wallet.Core.Texts;

namespace Vnti.Wallet.App.Pages;

/// <summary>A password entry with an eye at its end that shows or hides what was typed, as on the web (ADR-079).</summary>
internal sealed class PasswordBox : Grid
{
    private const int EyeWidth = 48;

    public PasswordBox(ReturnType returns)
    {
        // The entry fills the box and ends its text before the eye, which stands on the field itself.
        ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(new GridLength(EyeWidth))];
        Entry = new Entry { IsPassword = true, ReturnType = returns, MaxLength = FieldRules.MaximumPasswordLength, IsTextPredictionEnabled = false, IsSpellCheckEnabled = false, FlowDirection = FlowDirection.LeftToRight };
#if ANDROID
        Entry.HandlerChanged += (_, _) =>
        {
            if (Entry.Handler?.PlatformView is global::Android.Widget.EditText field && field.Context?.Resources?.DisplayMetrics is { } screen)
            {
                var room = (int)(EyeWidth * screen.Density);
                // The entry always runs left to right; the eye is at the end of the page's own direction.
                var onLeft = L.Direction == FlowDirection.RightToLeft;
                field.SetPadding(onLeft ? room : field.PaddingLeft, field.PaddingTop, onLeft ? field.PaddingRight : room, field.PaddingBottom);
            }
        };
#endif
        var slash = Icon.Line("M4,4 L20,20");
        slash.IsVisible = false;
        var eye = new Grid
        {
            WidthRequest = EyeWidth,
            MinimumHeightRequest = 48,
            // Without a colour the empty part of the box takes no touch.
            BackgroundColor = Colors.Transparent,
            Children =
            {
                Icon.Line(Icon.EyeOutline),
                Icon.Line(Icon.EyePupil),
                slash,
            },
        };
        SemanticProperties.SetDescription(eye, L.T("ui.password.show"));
        eye.Tapped(() =>
        {
            Entry.IsPassword = !Entry.IsPassword;
            Entry.CursorPosition = Entry.Text?.Length ?? 0;
            slash.IsVisible = !Entry.IsPassword;
            SemanticProperties.SetDescription(eye, L.T(Entry.IsPassword ? "ui.password.show" : "ui.password.hide"));
            return Task.CompletedTask;
        });
        this.Add(Entry, 0, 0);
        SetColumnSpan((BindableObject)Entry, 2);
        this.Add(eye, 1, 0);
    }

    public Entry Entry { get; }

    public string Value => Entry.Text ?? string.Empty;
}

/// <summary>
/// An action shown as a picture instead of a word (Ahmad, 29 December 2026), the same pictures as on the web. A screen
/// reader says the word. It is as large as a finger needs.
/// </summary>
internal sealed class Icon : Grid
{
    public const string EyeOutline = "M2,12 C5,6.8 8.3,5 12,5 C15.7,5 19,6.8 22,12 C19,17.2 15.7,19 12,19 C8.3,19 5,17.2 2,12 Z";
    public const string EyePupil = "M9,12 C9,10.3 10.3,9 12,9 C13.7,9 15,10.3 15,12 C15,13.7 13.7,15 12,15 C10.3,15 9,13.7 9,12 Z";
    private static readonly string[] Bin = ["M3,6 L21,6", "M8,6 L8,4 L16,4 L16,6", "M5,6 L6,21 L18,21 L19,6", "M10,11 L10,17", "M14,11 L14,17"];
    private static readonly string[] Back = ["M9,14 L4,9 L9,4", "M4,9 L15,9 C18.5,9 20,11.5 20,14.5 C20,17.5 18.5,20 15,20 L11,20"];

    private Icon(string says, string tone, string[] lines, Func<Task> run)
    {
        WidthRequest = 48;
        HeightRequest = 48;
        // Without a colour the empty part of the box takes no touch.
        BackgroundColor = Colors.Transparent;
        Draw(says, tone, lines);
        this.Tapped(run);
    }

    /// <param name="says">What a screen reader says, with the name of the file.</param>
    public static Icon View(Page page, string says, Func<Task> run) => Of(page, says, "Primary", [EyeOutline, EyePupil], run);

    public static Icon Delete(Page page, string says, Func<Task> run) => Of(page, says, "Danger", Bin, run);

    /// <summary>Shows whether this icon deletes or takes the deletion back.</summary>
    public void Undoes(bool undo, string says) => Draw(says, undo ? "Primary" : "Danger", undo ? Back : Bin);

    /// <summary>One line of a picture, drawn on a 24 by 24 field and coloured with the theme.</summary>
    public static Microsoft.Maui.Controls.Shapes.Path Line(string data, string tone = "Muted") => new Microsoft.Maui.Controls.Shapes.Path
    {
        Data = (Geometry)new PathGeometryConverter().ConvertFromInvariantString(data)!,
        WidthRequest = 24,
        HeightRequest = 24,
        StrokeThickness = 2,
        StrokeLineCap = PenLineCap.Round,
        StrokeLineJoin = PenLineJoin.Round,
        InputTransparent = true,
        HorizontalOptions = LayoutOptions.Center,
        VerticalOptions = LayoutOptions.Center,
    }.Themed(Shape.StrokeProperty, tone);

    private static Icon Of(Page page, string says, string tone, string[] lines, Func<Task> run)
    {
        Icon? icon = null;
        // RunAsync switches it off while it runs, so a second tap does nothing.
        icon = new Icon(says, tone, lines, () => Ui.RunAsync(page, icon, run));
        return icon;
    }

    private void Draw(string says, string tone, string[] lines)
    {
        Children.Clear();
        foreach (var line in lines)
        {
            Children.Add(Line(line, tone));
        }

        SemanticProperties.SetDescription(this, says);
    }
}

/// <summary>A drop-down: the chosen text in a box, and a page with the options, searchable when there are many.</summary>
internal sealed class ChoiceBox : Border
{
    /// <summary>The value of "not in the list", which stays in the list whatever is searched for.</summary>
    public const string Other = "*";

    private const int SearchFrom = 12;
    private readonly Label _text = new() { VerticalOptions = LayoutOptions.Center, LineBreakMode = LineBreakMode.TailTruncation, FontSize = 16 };
    private readonly string _placeholder;
    private IReadOnlyList<Choice> _options = [];
    private string? _title;

    /// <param name="optional">Offers "not given", which clears the choice.</param>
    public ChoiceBox(IReadOnlyList<Choice> options, string? value = null, string? placeholder = null, bool optional = false)
    {
        _placeholder = placeholder ?? L.T("apply.choose");
        Optional = optional;
        StrokeShape = new RoundRectangle { CornerRadius = 10 };
        StrokeThickness = 1;
        Padding = new Thickness(12, 0);
        MinimumHeightRequest = 48;
        this.Themed(StrokeProperty, "Outline");
        var arrow = new Label { Text = "▾", VerticalOptions = LayoutOptions.Center, FontSize = 16 }.Themed(Label.TextColorProperty, "Muted");
        AutomationProperties.SetIsInAccessibleTree(arrow, false);
        var row = new Grid { ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)], ColumnSpacing = 8 };
        row.Add(_text, 0, 0);
        row.Add(arrow, 1, 0);
        Content = row;
        var tap = new TapGestureRecognizer();
        tap.Tapped += async (_, _) => await OpenAsync();
        GestureRecognizers.Add(tap);
        Use(options, value);
    }

    public event EventHandler? Changed;

    public bool Optional { get; }

    /// <summary>A locked value is shown and cannot be changed.</summary>
    public bool Locked { get; init; }

    public string? Value { get; private set; }

    public string? Chosen => _options.FirstOrDefault(o => o.Value == Value)?.Text;

    public void Name(string title)
    {
        _title = title;
        Show();
    }

    /// <summary>Replaces the options; a value that is not among them is kept out.</summary>
    public void Use(IReadOnlyList<Choice> options, string? value)
    {
        _options = options;
        Value = options.Any(o => o.Value == value) ? value : null;
        Show();
    }

    public void Set(string? value)
    {
        if (value == Value)
        {
            return;
        }

        Value = _options.Any(o => o.Value == value) ? value : null;
        Show();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void Show()
    {
        _text.Text = Chosen ?? _placeholder;
        _text.Themed(Label.TextColorProperty, Value is null ? "Muted" : "OnSurface");
        SemanticProperties.SetDescription(this, $"{_title}: {_text.Text}");
    }

    private async Task OpenAsync()
    {
        if (Locked || !IsEnabled)
        {
            return;
        }

        var page = new ChoicePage(_title ?? _placeholder, _options, Value, Optional, _options.Count >= SearchFrom);
        await Ui.OpenOverAsync(Navigation, page);
        if (await page.Result is { } picked)
        {
            Set(picked.Value.Length == 0 ? null : picked.Value);
        }
    }

    private sealed class ChoicePage : ContentPage
    {
        private readonly TaskCompletionSource<Choice?> _result = new();

        public ChoicePage(string title, IReadOnlyList<Choice> options, string? value, bool optional, bool searchable)
        {
            Title = title;
            var shown = optional ? [new Choice(string.Empty, L.T("profile.employer.statusNone")), .. options] : options;
            var list = new CollectionView
            {
                ItemsSource = shown,
                SelectionMode = SelectionMode.None,
                EmptyView = new Label { Text = L.T("app.search.none"), Margin = 20, HorizontalTextAlignment = TextAlignment.Center },
                ItemTemplate = new DataTemplate(() => Row(value)),
            };
            var search = new SearchBar { Placeholder = L.T("ui.search"), IsVisible = searchable };
            search.TextChanged += (_, e) =>
            {
                var words = e.NewTextValue?.Trim() ?? string.Empty;
                list.ItemsSource = words.Length == 0 ? shown : shown.Where(o => o.Value == Other || o.Text.Contains(words, StringComparison.OrdinalIgnoreCase) || o.Code?.StartsWith(words, StringComparison.OrdinalIgnoreCase) == true).ToList();
            };
            ToolbarItems.Add(new ToolbarItem(L.T("ui.close"), null, async () => await FinishAsync(null)));
            var grid = new Grid { SafeAreaEdges = SafeAreaEdges.All, RowDefinitions = [new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star)] };
            grid.Add(search, 0, 0);
            grid.Add(list, 0, 1);
            Content = grid;
        }

        public Task<Choice?> Result => _result.Task;

        protected override bool OnBackButtonPressed()
        {
            _ = FinishAsync(null);
            return true;
        }

        private Grid Row(string? value)
        {
            var text = new Label { FontSize = 16, VerticalOptions = LayoutOptions.Center };
            text.SetBinding(Label.TextProperty, static (Choice c) => c.Text);
            var code = new Label { FontSize = 13, VerticalOptions = LayoutOptions.Center, Style = Ui.Caption };
            code.SetBinding(Label.TextProperty, static (Choice c) => c.Code);
            var row = new Grid { ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)], Padding = new Thickness(20, 0), MinimumHeightRequest = 52, ColumnSpacing = 12 };
            row.Add(text, 0, 0);
            row.Add(code, 1, 0);
            row.BindingContextChanged += (_, _) => text.FontAttributes = row.BindingContext is Choice c && c.Value == value ? FontAttributes.Bold : FontAttributes.None;
            var tap = new TapGestureRecognizer();
            tap.Tapped += async (_, _) => await FinishAsync(row.BindingContext as Choice);
            row.GestureRecognizers.Add(tap);
            return row;
        }

        private async Task FinishAsync(Choice? picked)
        {
            if (_result.Task.IsCompleted)
            {
                return;
            }

            await Ui.CloseOverAsync(this);
            _result.TrySetResult(picked);
        }
    }
}

/// <summary>A calendar date, empty until one is chosen.</summary>
internal sealed class DateBox : DatePicker
{
    public DateBox(DateOnly? value, DateOnly from, DateOnly to)
    {
        // Set the limits before the value: the picker moves a value outside them.
        MinimumDate = from.ToDateTime(TimeOnly.MinValue);
        MaximumDate = to.ToDateTime(TimeOnly.MinValue);
        Format = "dd/MM/yyyy";
        Date = value?.ToDateTime(TimeOnly.MinValue);
    }

    public DateOnly? Value => Date is { } date ? DateOnly.FromDateTime(date) : null;

    public void Set(DateOnly? value) => Date = value?.ToDateTime(TimeOnly.MinValue);
}

/// <summary>Two views in one row, or under each other when the screen is narrow or the text of the phone is large (ADR-097).</summary>
internal sealed class SideBySide : Grid
{
    private readonly View _second;
    private readonly double _needs;
    private bool? _row;

    /// <param name="needs">The width, at the normal text size, from which both fit in one row.</param>
    public SideBySide(View first, View second, double needs = 270)
    {
        _second = second;
        _needs = needs;
        ColumnSpacing = 12;
        RowSpacing = 14;
        RowDefinitions = [new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto)];
        ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star)];
        this.Add(first, 0, 0);
        this.Add(second, 1, 0);
        SizeChanged += (_, _) => Arrange();
    }

    private void Arrange()
    {
        var row = Width >= _needs * TextScale;
        if (Width <= 0 || row == _row)
        {
            return;
        }

        _row = row;
        ColumnDefinitions = row ? [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star)] : [new ColumnDefinition(GridLength.Star)];
        this.SetColumn(_second, row ? 1 : 0);
        this.SetRow(_second, row ? 0 : 1);
        RowSpacing = row ? 0 : 14;
    }

    private static double TextScale =>
#if ANDROID
        Platform.AppContext.Resources?.Configuration?.FontScale ?? 1;
#else
        1;
#endif
}

/// <summary>A phone number: the country's calling code from a list and the national number, checked for that country (ADR-063).</summary>
internal sealed class PhoneBox : VerticalStackLayout
{
    public PhoneBox(string? stored, string? defaultCountry)
    {
        Spacing = 6;
        var iso = PhoneNumbers.CountryOf(stored, defaultCountry) ?? defaultCountry;
        Code = new ChoiceBox(Countries.CallingCodes(), iso);
        Code.Name(L.T("phone.code"));
        Number = new Entry { Keyboard = Keyboard.Telephone, MaxLength = 20, Text = PhoneNumbers.National(stored, iso), FlowDirection = FlowDirection.LeftToRight };
        SemanticProperties.SetHint(Number, L.T("phone.number"));
        Children.Add(Code);
        Children.Add(FormField.Framed(Number));
    }

    public ChoiceBox Code { get; }

    public Entry Number { get; }

    public bool IsEmpty => string.IsNullOrWhiteSpace(Number.Text);

    public string? E164 => IsEmpty ? null : PhoneNumbers.E164(Number.Text!, Code.Value);

    public string? Check() => IsEmpty || E164 is not null ? null : L.T("phone.invalid", ("country", Countries.Name(Code.Value)));
}
