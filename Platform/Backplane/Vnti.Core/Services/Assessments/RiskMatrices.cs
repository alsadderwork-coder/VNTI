using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Messaging;

namespace Vnti.Core.Services.Assessments;

/// <summary>ADR-069: one published matrix of the library, as the designer lists it.</summary>
public sealed record RiskMatrixEntry(string Code, int Version, LocalText Name, string? Description, int Criteria, int Size);

/// <summary>ADR-069: a named risk matrix of the country's library: its name in each language and the matrix itself.</summary>
public sealed record RiskMatrixBody(LocalText Name, string? Description, RiskMatrixSettings Matrix);

/// <summary>
/// ADR-069: the country's library of named risk matrices. A risk assessment step names one by code; when the service
/// version is submitted, the published version is pinned in the step and the matrix is copied in, so a published
/// service never changes when the library does. A step that names none runs the country default.
/// </summary>
public static class RiskMatrices
{
    /// <summary>What a case records when the matrix in country settings produced its level.</summary>
    public const string Default = "DEFAULT";

    public const int MaxMatrices = 100;

    public static bool IsCode(string? code) =>
        code is { Length: >= 2 and <= 40 } && char.IsAsciiLetterUpper(code[0]) && code.All(c => char.IsAsciiLetterUpper(c) || char.IsAsciiDigit(c) || c == '-') && code != Default;

    /// <summary>The label a case keeps for the matrix that produced its level.</summary>
    public static string Label(string? code, int? version) => code is null ? Default : $"{code} v{version}";

    /// <summary>Problems in a library matrix: code, a name in at least one language, description length, and the matrix itself.</summary>
    public static IReadOnlyList<string> Problems(string code, RiskMatrixBody? body)
    {
        var problems = new List<string>();
        if (!IsCode(code))
        {
            problems.Add($"the code is 2 to 40 capital letters, digits or '-', starting with a letter, and not {Default}");
        }

        if (body is null)
        {
            problems.Add("the matrix is required");
            return problems;
        }

        if (body.Matrix is null)
        {
            problems.Add("the matrix is required");
            return problems;
        }

        if (body.Name is not { Count: > 0 } || body.Name.Values.Any(v => string.IsNullOrWhiteSpace(v) || v.Length > 120))
        {
            problems.Add("name: 1 to 120 characters in each language given");
        }

        if (body.Description is { Length: > 500 })
        {
            problems.Add("description: at most 500 characters");
        }

        if (body.Matrix.All.Count == 0)
        {
            problems.Add("a library matrix has at least one criterion");
        }

        problems.AddRange(RiskEvaluator.Validate(body.Matrix));
        return problems;
    }

    /// <summary>
    /// Pins and copies in the matrix of every risk assessment step that names one. <paramref name="resolve"/> returns
    /// the published version of a code (that version, or the latest when null) and its matrix, or null when there is none.
    /// </summary>
    public static (WorkflowDefinition Workflow, IReadOnlyList<string> Problems) Expand(WorkflowDefinition workflow, Func<string, int?, (int Version, RiskMatrixSettings Matrix)?> resolve)
    {
        var problems = new List<string>();
        if (!workflow.Steps.Any(Names))
        {
            return (workflow, problems);
        }

        var steps = workflow.Steps.Select(step =>
        {
            if (!Names(step))
            {
                return step;
            }

            if (resolve(step.RiskMatrix!, step.RiskMatrixVersion) is not { } found)
            {
                problems.Add($"step '{step.Id}': risk matrix '{step.RiskMatrix}'{(step.RiskMatrixVersion is { } v ? $" version {v}" : string.Empty)} is not published");
                return step;
            }

            return step with { RiskMatrixVersion = found.Version, RiskSnapshot = found.Matrix };
        }).ToList();
        return (workflow with { Steps = steps }, problems);
    }

    private static bool Names(WorkflowStep step) => step.Type == StepTypes.Activity && step.Activity == WorkflowActivities.RiskAssessment && step.RiskMatrix is not null;
}
