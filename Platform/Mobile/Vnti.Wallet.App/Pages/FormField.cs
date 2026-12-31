namespace Vnti.Wallet.App.Pages;

/// <summary>
/// One field of a form (FR-APP-066): its label with a red star when required, the input, and under it the error, which goes
/// as soon as the traveller changes the field (FR-APP-062).
/// </summary>
internal sealed class FormField : VerticalStackLayout
{
    private readonly Func<string?> _check;
    private readonly Label _error = new() { FontSize = 13, IsVisible = false };

    public FormField(string? label, View input, bool required, Func<string?> check, string? hint = null)
    {
        Spacing = 4;
        Input = input;
        _check = check;
        if (!string.IsNullOrEmpty(label))
        {
            Children.Add(Caption(label, required, bold: true));
            // A hint, not a description: on Android a description hides the typed value from a screen reader. The pictures of
            // the chip question speak for themselves.
            if (input is not ChipChoice)
            {
                var hintFor = input switch { PasswordBox password => password.Entry, IconBox box => box.Entry, _ => input };
                SemanticProperties.SetHint(hintFor, required ? L.T("app.a11y.required", ("label", label)) : label);
            }

            (input as ChoiceBox)?.Name(label);
        }

        Children.Add(input is Entry or Editor or DatePicker or PasswordBox ? Framed(input) : input);
        if (!string.IsNullOrEmpty(hint))
        {
            Children.Add(Ui.Note(hint));
        }

        _error.Themed(Label.TextColorProperty, "Danger");
        Children.Add(_error);
        Watch(input);
    }

    public View Input { get; }

    /// <summary>A typed input in the same box as a drop-down, thicker while it is typed in (ADR-098).</summary>
    public static Grid Framed(View input)
    {
        var frame = new Border { StrokeThickness = 1, StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 10 }, BackgroundColor = Colors.Transparent, InputTransparent = true }.Themed(Border.StrokeProperty, "Outline");
        var typed = input is PasswordBox password ? password.Entry : input;
        typed.Focused += (_, _) => frame.StrokeThickness = 2;
        typed.Unfocused += (_, _) => frame.StrokeThickness = 1;
#if ANDROID
        // The box is the frame, so Android's own line under the text goes.
        void Bare() => (typed.Handler?.PlatformView as global::Android.Views.View)?.Background = null;
        typed.HandlerChanged += (_, _) => Bare();
        Bare();
#endif
        input.Margin = new Thickness(8, 0);
        return new Grid { MinimumHeightRequest = 48, Children = { frame, input } };
    }

    /// <summary>The words of a field, with the red star of a required one.</summary>
    public static Label Caption(string text, bool required, bool bold = false)
    {
        var words = new FormattedString { Spans = { new Span { Text = text } } };
        if (required)
        {
            var star = new Span { Text = " *", FontAttributes = FontAttributes.Bold };
            words.Spans.Add(star.Themed(Span.TextColorProperty, "Danger"));
        }

        return new Label { FormattedText = words, FontSize = 14, FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None, VerticalOptions = LayoutOptions.Center };
    }

    /// <summary>A text field. The label stands above it, so the entry itself starts empty.</summary>
    public static FormField Text(string label, Entry entry, Func<string?, string?> check, bool required = true, string? hint = null) =>
        new(label, entry, required, () => check(entry.Text), hint);

    /// <summary>A text field with the usual rule: a required one is filled in.</summary>
    public static FormField Text(string label, Entry entry, bool required, string? hint = null) =>
        new(label, entry, required, () => required ? L.Rules.Filled(entry.Text) : null, hint);

    /// <summary>A required input in a box with its picture, on the signed-out pages.</summary>
    public static FormField Boxed(string label, IconBox input, Func<string?> check, string? hint = null) => new(label, input, required: true, check, hint);

    public static FormField Choice(string label, ChoiceBox choice, bool required = true, string? hint = null, string? empty = null) =>
        new(label, choice, required, () => required && choice.Value is null ? empty ?? L.T("app.rule.choose") : null, hint);

    public static FormField Date(string label, DateBox date, bool required = true, string? hint = null) =>
        new(label, date, required, () => required && date.Value is null ? L.T("app.rule.date") : null, hint);

    public void Fail(string? message)
    {
        _error.Text = message;
        _error.IsVisible = !string.IsNullOrEmpty(message);
    }

    /// <summary>The traveller changed the input. Also called for one without a change event of its own, such as an attached file.</summary>
    public void Changed()
    {
        Fail(null);
        for (Element? parent = Parent; parent is not null; parent = parent.Parent)
        {
            if (parent is LivePage page)
            {
                page.Typed = true;
                break;
            }
        }
    }

    /// <summary>Checks every field, shows each error under its field, and brings the first one into view.</summary>
    public static async Task<bool> CheckAsync(params IEnumerable<FormField> fields)
    {
        FormField? first = null;
        foreach (var field in fields)
        {
            var problem = field.IsVisible ? field._check() : null;
            field.Fail(problem);
            first ??= problem is null ? null : field;
        }

        if (first is null)
        {
            return true;
        }

        SemanticScreenReader.Announce(first._error.Text);
        await first.RevealAsync();
        return false;
    }

    public async Task RevealAsync()
    {
        for (Element? parent = Parent; parent is not null; parent = parent.Parent)
        {
            if (parent is ScrollView scroll)
            {
                await scroll.ScrollToAsync(this, ScrollToPosition.MakeVisible, animated: true);
                break;
            }
        }
    }

    private void Watch(View input)
    {
        switch (input)
        {
            case InputView text:
                text.TextChanged += (_, _) => Changed();
                break;
            case ChoiceBox choice:
                choice.Changed += (_, _) => Changed();
                break;
            case ChipChoice chip:
                chip.Changed += (_, _) => Changed();
                break;
            case Picker picker:
                picker.SelectedIndexChanged += (_, _) => Changed();
                break;
            case DatePicker date:
                date.DateSelected += (_, _) => Changed();
                break;
            case CheckBox box:
                box.CheckedChanged += (_, _) => Changed();
                break;
            case TimePicker time:
                time.TimeSelected += (_, _) => Changed();
                break;
            case Switch toggle:
                toggle.Toggled += (_, _) => Changed();
                break;
            case Layout layout:
                foreach (var child in layout.Children.OfType<View>())
                {
                    Watch(child);
                }

                break;
        }
    }
}
