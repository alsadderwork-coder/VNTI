using System.Globalization;
using Vnti.Core.Services.Messaging;

namespace Vnti.Core.Services.Catalogue;

/// <summary>
/// ADR-059: a form a country designs in its forms library (as AMAN's form designer): rows of one to four columns, each
/// column holding controls and, at most two levels deep, rows of its own. Labels are per language; nothing is HTML.
/// </summary>
public sealed record FormLayout(IReadOnlyList<FormRow> Rows, int Version = 1)
{
    public const int MaxDepth = 2;
    public const int MaxColumns = 4;
    public const int MaxControls = 60;

    /// <summary>Every control, in reading order (row by row, column by column, nested rows after a column's controls).</summary>
    public IEnumerable<FormControl> Controls() => Walk(Rows);

    private static IEnumerable<FormControl> Walk(IReadOnlyList<FormRow>? rows)
    {
        foreach (var row in rows ?? [])
        {
            foreach (var column in row.Columns ?? [])
            {
                foreach (var control in column.Controls ?? [])
                {
                    yield return control;
                }

                foreach (var nested in Walk(column.Rows))
                {
                    yield return nested;
                }
            }
        }
    }

    /// <summary>
    /// The fields of the form as questions of the product, so required answers, choices, sealing and the officer's view
    /// work as for the product's own questions. Headings ask nothing and are left out.
    /// </summary>
    public IReadOnlyList<QuestionDefinition> Questions(string defaultLanguage) =>
        Controls().Where(c => c.Kind != FormControlKinds.Heading).Select(c => new QuestionDefinition(
            c.Id,
            c.Label?.For(defaultLanguage, defaultLanguage) is { Length: > 0 } label ? label : c.Id,
            c.Kind switch
            {
                FormControlKinds.Datepicker => QuestionDefinition.Date,
                FormControlKinds.ComboList => QuestionDefinition.Choice,
                _ => QuestionDefinition.Text,
            },
            c.Required,
            c.Label,
            c.Hint,
            c.Kind == FormControlKinds.ComboList ? c.Lookup : null)).ToList();

    /// <summary>
    /// Problems in the design: structure, control ids, kinds, labels and the lookups a list takes its options from
    /// (not checked when <paramref name="lookups"/> is null, as in the library).
    /// </summary>
    public IEnumerable<string> Validate(string field, string defaultLanguage, IReadOnlyDictionary<string, IReadOnlyList<LookupOption>>? lookups)
    {
        if (Rows is not { Count: > 0 })
        {
            yield return $"{field}: add at least one row";
            yield break;
        }

        foreach (var problem in CheckRows(Rows, field, 1))
        {
            yield return problem;
        }

        var controls = Controls().ToList();
        if (controls.Count > MaxControls)
        {
            yield return $"{field}: at most {MaxControls} controls";
        }

        if (!controls.Any(c => c.Kind != FormControlKinds.Heading))
        {
            yield return $"{field}: add at least one field the traveller fills in";
        }

        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var control in controls)
        {
            var name = $"{field} control '{control.Id}'";
            if (!IsControlId(control.Id))
            {
                yield return $"{field}: control id '{control.Id}' must be 1 to 40 letters, digits or '-', starting with a letter";
            }
            else if (!ids.Add(control.Id))
            {
                yield return $"{field}: control id '{control.Id}' is used twice";
            }

            if (!FormControlKinds.All.Contains(control.Kind))
            {
                yield return $"{name}: unknown kind '{control.Kind}'";
            }

            foreach (var problem in control.Label?.Validate($"{name} label", defaultLanguage, 200) ?? [$"{name}: a label is required"])
            {
                yield return problem;
            }

            foreach (var problem in control.Hint?.Validate($"{name} hint", defaultLanguage, 500) ?? [])
            {
                yield return problem;
            }

            if (control.Kind == FormControlKinds.Heading && control.Required)
            {
                yield return $"{name}: a heading cannot be required";
            }

            // A library form is checked without lookups (null): the service that uses it must have the lookup.
            if (control.Kind == FormControlKinds.ComboList && (string.IsNullOrWhiteSpace(control.Lookup) || (lookups is not null && !lookups.ContainsKey(control.Lookup))))
            {
                yield return $"{name}: a list names one of the service's lookups";
            }

            if (control.Kind != FormControlKinds.ComboList && control.Lookup is not null)
            {
                yield return $"{name}: only a list takes a lookup";
            }
        }
    }

    /// <summary>
    /// The first answer of this form that its control does not accept, or null: a date as yyyy-MM-dd, a toggle as yes
    /// or no (a required toggle must be yes, it is a confirmation), text within its length. Required and list answers
    /// are checked with the product's questions.
    /// </summary>
    public string? InvalidAnswer(IReadOnlyDictionary<string, string> answers)
    {
        foreach (var control in Controls())
        {
            if (!answers.TryGetValue(control.Id, out var value) || string.IsNullOrWhiteSpace(value))
            {
                continue;
            }

            var label = control.Label?.Values.FirstOrDefault() ?? control.Id;
            var ok = control.Kind switch
            {
                FormControlKinds.Datepicker => DateOnly.TryParseExact(value.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _),
                FormControlKinds.Toggle => value.Trim() is FormControlKinds.Yes || (value.Trim() == FormControlKinds.No && !control.Required),
                FormControlKinds.Textbox => value.Length <= 200,
                FormControlKinds.Textarea => value.Length <= 2000,
                FormControlKinds.Heading => false,
                _ => true,
            };
            if (!ok)
            {
                return label;
            }
        }

        return null;
    }

    private static IEnumerable<string> CheckRows(IReadOnlyList<FormRow> rows, string field, int depth)
    {
        if (depth > MaxDepth)
        {
            yield return $"{field}: rows nest at most {MaxDepth} levels deep";
            yield break;
        }

        foreach (var row in rows)
        {
            if (row.ColumnCount is < 1 or > MaxColumns || row.Columns is null || row.Columns.Count != row.ColumnCount)
            {
                yield return $"{field}: row '{row.Id}' needs 1 to {MaxColumns} columns, as many as its column count";
                continue;
            }

            foreach (var column in row.Columns)
            {
                if (column.Rows is { Count: > 0 } nested)
                {
                    foreach (var problem in CheckRows(nested, field, depth + 1))
                    {
                        yield return problem;
                    }
                }
            }
        }
    }

    internal static bool IsControlId(string? id) =>
        id is { Length: >= 1 and <= 40 } && char.IsAsciiLetter(id[0]) && id.All(c => char.IsAsciiLetterOrDigit(c) || c == '-');
}

public sealed record FormRow(string Id, int ColumnCount, IReadOnlyList<FormColumn> Columns);

public sealed record FormColumn(string Id, IReadOnlyList<FormControl> Controls, IReadOnlyList<FormRow>? Rows = null);

/// <summary>One control (AMAN's kinds). <paramref name="Lookup"/> names the service lookup a list takes its options from.</summary>
public sealed record FormControl(string Id, string Kind, LocalText Label, LocalText? Hint = null, bool Required = false, string? Lookup = null);

public static class FormControlKinds
{
    public const string Heading = "heading";
    public const string Textbox = "textbox";
    public const string Textarea = "textarea";
    public const string Toggle = "toggle";
    public const string Datepicker = "datepicker";
    public const string ComboList = "comboList";

    public const string Yes = "yes";
    public const string No = "no";

    public static readonly IReadOnlyList<string> All = [Heading, Textbox, Textarea, Toggle, Datepicker, ComboList];
}

/// <summary>
/// ADR-059: a form a service asks for, for the listed nationalities (ICAO codes), or for every other nationality when
/// the list is empty. The design names the library form by code; submission for publication copies its name and layout
/// in, so a published version never changes when the library form does.
/// </summary>
public sealed record ApplicantForm(string Code, IReadOnlyList<string>? Nationalities = null, LocalText? Name = null, FormLayout? Layout = null)
{
    public const int MaxForms = 10;

    public bool IsDefault => Nationalities is not { Count: > 0 };
}

/// <summary>Picking and checking a service's applicant forms, shared by the node (definition) and the home (publication).</summary>
public static class ApplicantForms
{
    /// <summary>The form for an applicant's nationality: the form that lists it, else the form for every other nationality, else none.</summary>
    public static ApplicantForm? For(IReadOnlyList<ApplicantForm>? forms, string? nationality) =>
        forms is not { Count: > 0 } ? null
        : (nationality is null ? null : forms.FirstOrDefault(f => f.Nationalities?.Contains(nationality, StringComparer.Ordinal) == true))
          ?? forms.FirstOrDefault(f => f.IsDefault);

    /// <summary>The service's questions followed by the fields of the applicant's form.</summary>
    public static IReadOnlyList<QuestionDefinition> QuestionsFor(IReadOnlyList<QuestionDefinition> questions, IReadOnlyList<ApplicantForm>? forms, string? nationality, string defaultLanguage) =>
        For(forms, nationality)?.Layout is { } layout ? [.. questions, .. layout.Questions(defaultLanguage)] : questions;

    /// <summary>Problems in the forms a service lists. <paramref name="resolved"/> is false for a design, which may name forms only.</summary>
    public static IEnumerable<string> Validate(IReadOnlyList<ApplicantForm>? forms, IReadOnlyList<QuestionDefinition> questions, IReadOnlyDictionary<string, IReadOnlyList<LookupOption>>? lookups, string defaultLanguage, bool resolved)
    {
        if (forms is not { Count: > 0 })
        {
            yield break;
        }

        if (forms.Count > ApplicantForm.MaxForms)
        {
            yield return $"at most {ApplicantForm.MaxForms} applicant forms";
        }

        if (forms.Select(f => f.Code).Distinct(StringComparer.Ordinal).Count() != forms.Count)
        {
            yield return "each applicant form is listed once";
        }

        if (forms.Count(f => f.IsDefault) > 1)
        {
            yield return "only one applicant form may be for every other nationality";
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var questionIds = questions.Select(q => q.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var form in forms)
        {
            if (!IsFormCode(form.Code))
            {
                yield return $"applicant form code '{form.Code}' must be 2 to 40 capital letters, digits or '-'";
            }

            foreach (var code in form.Nationalities ?? [])
            {
                if (code.Length != 3 || !code.All(char.IsAsciiLetterUpper))
                {
                    yield return $"form '{form.Code}': '{code}' is not an ICAO nationality code (three capital letters)";
                }
                else if (!seen.Add(code))
                {
                    yield return $"nationality {code} has more than one applicant form";
                }
            }

            if (form.Layout is null)
            {
                if (resolved)
                {
                    yield return $"form '{form.Code}' has no layout";
                }

                continue;
            }

            foreach (var problem in form.Name?.Validate($"form '{form.Code}' name", defaultLanguage, 120) ?? [])
            {
                yield return problem;
            }

            foreach (var problem in form.Layout.Validate($"form '{form.Code}'", defaultLanguage, lookups ?? new Dictionary<string, IReadOnlyList<LookupOption>>()))
            {
                yield return problem;
            }

            foreach (var control in form.Layout.Controls().Where(c => questionIds.Contains(c.Id)))
            {
                yield return $"form '{form.Code}': control id '{control.Id}' is also a question of the service";
            }
        }
    }

    /// <summary>Problems in a library form, in the language its author writes in. A service checks it again in its own language.</summary>
    public static IReadOnlyList<string> LibraryProblems(LocalText? name, FormLayout? layout, string? language)
    {
        var lang = string.IsNullOrWhiteSpace(language) ? ContentLanguages.Default : language;
        if (name is null || layout is null)
        {
            return ["a form has a name and a layout"];
        }

        return name.Validate("name", lang, 120).Concat(layout.Validate("form", lang, null)).ToList();
    }

    public static bool IsFormCode(string? code) =>
        code is { Length: >= 2 and <= 40 } && char.IsAsciiLetterUpper(code[0]) && code.All(c => char.IsAsciiLetterUpper(c) || char.IsAsciiDigit(c) || c == '-');
}
