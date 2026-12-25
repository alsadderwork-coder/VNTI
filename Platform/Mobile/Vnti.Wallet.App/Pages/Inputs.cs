using Microsoft.Maui.Controls.Shapes;
using Vnti.Wallet.Core.Texts;

namespace Vnti.Wallet.App.Pages;

/// <summary>A password entry with a button that shows or hides what was typed, as on the web (ADR-079).</summary>
internal sealed class PasswordBox : Grid
{
    public PasswordBox(ReturnType returns)
    {
        ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)];
        Entry = new Entry { IsPassword = true, ReturnType = returns, MaxLength = FieldRules.MaximumPasswordLength, IsTextPredictionEnabled = false, IsSpellCheckEnabled = false, FlowDirection = FlowDirection.LeftToRight };
        var show = new Button { Text = L.T("ui.password.show"), Style = Ui.Style("LinkButton"), FontSize = 13, Padding = new Thickness(10, 0), VerticalOptions = LayoutOptions.Center };
        SemanticProperties.SetDescription(show, L.T("ui.password.show"));
        show.Clicked += (_, _) =>
        {
            Entry.IsPassword = !Entry.IsPassword;
            Entry.CursorPosition = Entry.Text?.Length ?? 0;
            show.Text = L.T(Entry.IsPassword ? "ui.password.show" : "ui.password.hide");
            SemanticProperties.SetDescription(show, L.T(Entry.IsPassword ? "ui.password.show" : "ui.password.hide"));
        };
        this.Add(Entry, 0, 0);
        this.Add(show, 1, 0);
    }

    public Entry Entry { get; }

    public string Value => Entry.Text ?? string.Empty;
}

/// <summary>A drop-down: the chosen text in a box, and a page with the options, searchable when there are many.</summary>
internal sealed class ChoiceBox : Border
{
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
                list.ItemsSource = words.Length == 0 ? shown : shown.Where(o => o.Text.Contains(words, StringComparison.OrdinalIgnoreCase) || o.Code?.StartsWith(words, StringComparison.OrdinalIgnoreCase) == true).ToList();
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

            await Ui.CloseOverAsync(Navigation);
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
        Children.Add(Number);
    }

    public ChoiceBox Code { get; }

    public Entry Number { get; }

    public bool IsEmpty => string.IsNullOrWhiteSpace(Number.Text);

    public string? E164 => IsEmpty ? null : PhoneNumbers.E164(Number.Text!, Code.Value);

    public string? Check() => IsEmpty || E164 is not null ? null : L.T("phone.invalid", ("country", Countries.Name(Code.Value)));
}
