using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Messaging;

namespace Vnti.Core.Services.Applications;

/// <summary>
/// Ahmad 23 December 2026: what an officer can ask for in "Request information": the active items of the country's
/// lookup <see cref="LookupCode"/> and five "additional documents", which the officer describes in the note.
/// </summary>
public static class InformationDocuments
{
    public const string LookupCode = "information-documents";
    public const int AdditionalCount = 5;

    public static readonly IReadOnlyList<LookupOption> Additional =
        [.. Enumerable.Range(1, AdditionalCount).Select(i => new LookupOption($"additional-{i}", LocalText.Of(("en", $"Additional document {i}"), ("ar", $"مستند إضافي {i}"))))];

    /// <summary>The choices in the order they are shown. The additional ones are always offered, whatever the lookup holds.</summary>
    public static IReadOnlyList<LookupOption> Choices(IReadOnlyList<LookupOption>? lookup) =>
        [.. (lookup ?? []).Where(o => !Additional.Any(a => a.Code == o.Code)), .. Additional];

    /// <summary>The documents with the labels of their codes; null with <paramref name="problem"/> set when one is not a choice or is asked twice.</summary>
    public static IReadOnlyList<RequestedDocument>? Resolve(IReadOnlyList<RequestedDocument> asked, IReadOnlyList<LookupOption> choices, string language, out string? problem)
    {
        problem = null;
        if (asked.Select(d => d.Code).Distinct(StringComparer.Ordinal).Count() != asked.Count)
        {
            problem = "ask for each document once";
            return null;
        }

        var resolved = new List<RequestedDocument>();
        foreach (var document in asked)
        {
            if (choices.FirstOrDefault(c => c.Code == document.Code) is not { } choice)
            {
                problem = $"'{document.Code ?? document.Name}' is not in the documents list (Workflow > Lookups, {LookupCode})";
                return null;
            }

            resolved.Add(new RequestedDocument(choice.Label.For(language), document.Required, choice.Code, choice.Label));
        }

        return resolved;
    }
}
