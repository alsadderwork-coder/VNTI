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
            // A hint, not a description: on Android a description hides the typed value from a screen reader.
            SemanticProperties.SetHint(input, required ? $"{label}, required" : label);
        }

        Children.Add(input);
        if (!string.IsNullOrEmpty(hint))
        {
            Children.Add(Ui.Note(hint));
        }

        _error.Themed(Label.TextColorProperty, "Danger");
        Children.Add(_error);
        Watch(input);
    }

    public View Input { get; }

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
    public static FormField Text(string label, Entry entry, Func<string?, string?>? check = null, bool required = true, string? hint = null) =>
        new(label, entry, required, () => check?.Invoke(entry.Text), hint);

    public static FormField Choice(string label, Picker picker, string empty, bool required = true, string? hint = null) =>
        new(label, picker, required, () => required && picker.SelectedIndex < 0 ? empty : null, hint);

    public void Fail(string? message)
    {
        _error.Text = message;
        _error.IsVisible = !string.IsNullOrEmpty(message);
    }

    /// <summary>For inputs without a change event of their own, such as an attached file.</summary>
    public void Changed() => Fail(null);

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
            case Picker picker:
                picker.SelectedIndexChanged += (_, _) => Changed();
                break;
            case DatePicker date:
                date.DateSelected += (_, _) => Changed();
                break;
            case CheckBox box:
                box.CheckedChanged += (_, _) => Changed();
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
