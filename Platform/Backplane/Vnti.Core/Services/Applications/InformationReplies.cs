using Vnti.Core.Services.Messaging;

namespace Vnti.Core.Services.Applications;

/// <summary>
/// O37: the rules for a traveller's answer to an information request. The home service checks them before it sends
/// the answer; the node checks them again when the answer arrives.
/// </summary>
public static class InformationReplies
{
    public const int MaxResponseLength = 4000;
    public const int MaxFileBytes = 5 * 1024 * 1024;
    public const int MaxTotalBytes = 10 * 1024 * 1024;

    /// <summary>File types accepted for a requested document.</summary>
    public static readonly IReadOnlyList<string> MediaTypes = ["application/pdf", "image/jpeg", "image/png"];

    /// <summary>The attachment code of the requested document at <paramref name="index"/> (0-based): "rfi-1", "rfi-2", ...</summary>
    public static string DocumentCode(int index) => $"rfi-{index + 1}";

    /// <summary>The form's answers only, trimmed; answers to fields the form does not have are dropped.</summary>
    public static Dictionary<string, string> FormAnswers(InformationForm? form, IReadOnlyDictionary<string, string>? answers)
    {
        if (form is null || answers is null)
        {
            return [];
        }

        var questions = form.Layout.Questions(form.DefaultLanguage);
        return questions.Where(q => answers.ContainsKey(q.Id)).ToDictionary(q => q.Id, q => (answers[q.Id] ?? string.Empty).Trim(), StringComparer.Ordinal);
    }

    /// <summary>The form's answers with the labels they were asked with; a choice reads as its label.</summary>
    public static IReadOnlyList<(string Field, string Label, string Value)> Labelled(InformationForm? form, IReadOnlyDictionary<string, string>? answers) =>
        form is null || answers is null ? [] : [.. form.Layout.Questions(form.DefaultLanguage).Where(q => answers.ContainsKey(q.Id)).Select(q =>
        {
            var value = answers[q.Id];
            var option = q.Kind == QuestionDefinition.Choice && q.Lookup is { } lookup ? form.Lookups?.GetValueOrDefault(lookup)?.FirstOrDefault(o => o.Code == value) : null;
            return (q.Id, q.Label, option?.Label.For(form.DefaultLanguage) ?? value);
        })];

    /// <summary>The name the request gave the document with this code.</summary>
    public static string NameOf(InformationRequestView request, string code)
    {
        ArgumentNullException.ThrowIfNull(request);
        return (request.Documents ?? []).Where((_, i) => DocumentCode(i) == code).FirstOrDefault()?.Name ?? code;
    }

    /// <summary>What is wrong with an answer: missing text, a required document or form field, a bad choice.</summary>
    public static IReadOnlyList<string> Problems(InformationRequestView request, string? response, IReadOnlyDictionary<string, string> formAnswers, IReadOnlyCollection<string> documentCodes)
    {
        var problems = new List<string>();
        var asksMore = request.Documents is { Count: > 0 } || request.Form is not null;
        if ((response?.Length ?? 0) > MaxResponseLength)
        {
            problems.Add($"the answer is at most {MaxResponseLength} characters");
        }

        if (!asksMore && string.IsNullOrWhiteSpace(response))
        {
            problems.Add("an answer is required");
        }

        var documents = request.Documents ?? [];
        for (var i = 0; i < documents.Count; i++)
        {
            if (documents[i].Required && !documentCodes.Contains(DocumentCode(i)))
            {
                problems.Add($"upload {documents[i].Name}");
            }
        }

        foreach (var code in documentCodes.Where(c => !Enumerable.Range(0, documents.Count).Select(DocumentCode).Contains(c)))
        {
            problems.Add($"'{code}' is not a document this request asks for");
        }

        if (request.Form is { } form)
        {
            var questions = form.Layout.Questions(form.DefaultLanguage);
            foreach (var missing in questions.Where(q => q.Required && (!formAnswers.TryGetValue(q.Id, out var a) || string.IsNullOrWhiteSpace(a))))
            {
                problems.Add($"answer {missing.Label}");
            }

            if (Lookup.InvalidChoice(questions, form.Lookups, formAnswers) is { } invalid)
            {
                problems.Add($"choose one of the listed answers for {invalid}");
            }

            if (form.Layout.InvalidAnswer(formAnswers) is { } bad)
            {
                problems.Add($"check your answer to {bad}");
            }
        }

        return problems;
    }
}
