using System.Globalization;

namespace Vnti.Wallet.App.Pages;

/// <summary>
/// What a country asks in words (ADR-042, ADR-059): its questions, then the form it set for the traveller's nationality.
/// The same fields serve the guided application, adding a country, and the answer to an information request (O37). An
/// answer is the option's code, yes or no, or a date as yyyy-MM-dd; the service checks every answer again.
/// </summary>
internal sealed class AnswerFields : VerticalStackLayout
{
    private readonly Dictionary<string, Func<string>> _values = [];
    private readonly List<FormField> _fields = [];
    private readonly IReadOnlyDictionary<string, string> _saved;
    private readonly string? _language;
    private readonly Dictionary<string, List<LookupOption>>? _lookups;

    private AnswerFields(string? defaultLanguage, Dictionary<string, List<LookupOption>>? lookups, IReadOnlyDictionary<string, string>? saved)
    {
        Spacing = 12;
        _language = defaultLanguage;
        _lookups = lookups;
        _saved = saved ?? new Dictionary<string, string>();
    }

    public IReadOnlyList<FormField> Fields => _fields;

    public Dictionary<string, string> Answers => _values.ToDictionary(v => v.Key, v => v.Value());

    public static AnswerFields Of(Publication service, string? nationality, IReadOnlyDictionary<string, string>? saved = null)
    {
        var fields = new AnswerFields(service.DefaultLanguage, service.Lookups, saved);
        foreach (var q in service.Questions)
        {
            fields.Add(q.Id, RichContent.Text(q.Labels, service.DefaultLanguage, q.Label), q.Hint, q.Kind, q.Required, q.Lookup);
        }

        if (ApplicationRules.FormFor(service.Forms, nationality) is { Layout: { } layout } form)
        {
            fields.Children.Add(Ui.SectionTitle(RichContent.Text(form.Name, service.DefaultLanguage, L.T("apply.form"))));
            fields.Add(layout);
        }

        return fields;
    }

    public static AnswerFields Of(InformationFormView form)
    {
        var fields = new AnswerFields(form.DefaultLanguage, form.Lookups, null);
        fields.Children.Add(Ui.SectionTitle(RichContent.Text(form.Name, form.DefaultLanguage, L.T("apply.form"))));
        fields.Add(form.Layout);
        return fields;
    }

    private void Add(FormLayoutView layout)
    {
        foreach (var c in layout.Controls())
        {
            Add(c.Id, RichContent.Text(c.Label, _language, c.Id), c.Hint, c.Kind, c.Required, c.Lookup);
        }
    }

    private void Add(string id, string label, Dictionary<string, string>? hintText, string kind, bool required, string? lookup)
    {
        var hint = RichContent.Text(hintText, _language);
        var saved = _saved.GetValueOrDefault(id);
        var caption = required || kind == "toggle" ? label : $"{label} {L.T("apply.optional")}";
        FormField field;
        switch (kind)
        {
            case "heading":
                Children.Add(Ui.SectionTitle(label));
                Children.Add(Ui.Note(hint));
                return;
            case "choice" or "comboList":
                var choice = new ChoiceBox([.. (_lookups?.GetValueOrDefault(lookup ?? string.Empty) ?? []).Select(o => new Choice(o.Code, RichContent.Text(o.Label, _language, o.Code)))], saved, optional: !required);
                _values[id] = () => choice.Value ?? string.Empty;
                field = FormField.Choice(caption, choice, required, hint);
                break;
            case "toggle":
                var box = new CheckBox { IsChecked = saved == "yes" };
                _values[id] = () => box.IsChecked ? "yes" : "no";
                field = new FormField(null, Ui.Tick(box, FormField.Caption(caption, required)), required, () => required && !box.IsChecked ? L.T("app.rule.tick") : null, hint);
                break;
            case "date" or "datepicker":
                var date = new DateBox(DateOnly.TryParseExact(saved, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null, new DateOnly(1900, 1, 1), new DateOnly(2100, 12, 31));
                _values[id] = () => date.Value?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? string.Empty;
                field = FormField.Date(caption, date, required, hint);
                break;
            case "textarea":
                var area = new Editor { Text = saved, HeightRequest = 100, MaxLength = 2000 };
                _values[id] = () => area.Text?.Trim() ?? string.Empty;
                field = new FormField(caption, area, required, () => required ? L.Rules.Filled(area.Text) : null, hint);
                break;
            default:
                var number = kind == "number";
                var entry = new Entry { Text = saved, MaxLength = 200, Keyboard = number ? Keyboard.Numeric : Keyboard.Default };
                _values[id] = () => entry.Text?.Trim() ?? string.Empty;
                field = FormField.Text(caption, entry, v => (required ? L.Rules.Filled(v) : null) ?? (number ? L.Rules.Number(v) : null), required, hint);
                break;
        }

        _fields.Add(field);
        Children.Add(field);
    }
}
