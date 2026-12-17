using Vnti.Core.Services.Catalogue;

namespace Vnti.Core.Services.Assessments;

/// <summary>ADR-049 decision 5: the axis a risk criterion scores.</summary>
public static class RiskAxes
{
    public const string Likelihood = "likelihood";
    public const string Severity = "severity";

    public static readonly IReadOnlyList<string> All = [Likelihood, Severity];
}

/// <summary>Risk levels, lowest first.</summary>
public static class RiskLevels
{
    public const string Low = "low";
    public const string Medium = "medium";
    public const string High = "high";
    public const string Critical = "critical";

    public static readonly IReadOnlyList<string> All = [Low, Medium, High, Critical];
}

/// <summary>One criterion: when its condition matches, its axis scores at least <see cref="Score"/> (1 to 5).</summary>
public sealed record RiskCriterion(string Id, string Name, string Axis, int Score, ConditionGroup When);

/// <summary>
/// A country's risk matrix (ADR-049 decision 5, after AMAN's likelihood by severity matrix). Each axis takes the
/// highest score of the criteria that match, 1 when none does; the level is likelihood times severity, in the
/// bands the country sets. The level is the country's own: it never travels to another country or the traveller.
/// </summary>
public sealed record RiskMatrixSettings(IReadOnlyList<RiskCriterion>? Criteria = null, int MediumFrom = 5, int HighFrom = 10, int CriticalFrom = 17)
{
    public const int MaxCriteria = 50;

    public static readonly RiskMatrixSettings Empty = new([]);

    public IReadOnlyList<RiskCriterion> All => Criteria ?? [];
}

/// <summary>The matched criterion, for the officer.</summary>
public sealed record RiskMatch(string Id, string Name, string Axis, int Score, string Explanation);

public sealed record RiskResult(string Level, int Likelihood, int Severity, IReadOnlyList<RiskMatch> Matched)
{
    public int Score => Likelihood * Severity;
}

public static class RiskEvaluator
{
    public static RiskResult Evaluate(RiskMatrixSettings matrix, IReadOnlyDictionary<string, string?> facts)
    {
        ArgumentNullException.ThrowIfNull(matrix);
        ArgumentNullException.ThrowIfNull(facts);
        var matched = new List<RiskMatch>();
        foreach (var criterion in matrix.All)
        {
            var result = ConditionEvaluator.Evaluate(criterion.When, facts);
            if (result.Matched)
            {
                matched.Add(new RiskMatch(criterion.Id, criterion.Name, criterion.Axis, criterion.Score, result.Explanation));
            }
        }

        var likelihood = matched.Where(m => m.Axis == RiskAxes.Likelihood).Select(m => m.Score).DefaultIfEmpty(1).Max();
        var severity = matched.Where(m => m.Axis == RiskAxes.Severity).Select(m => m.Score).DefaultIfEmpty(1).Max();
        return new RiskResult(LevelOf(matrix, likelihood * severity), likelihood, severity, matched);
    }

    public static string LevelOf(RiskMatrixSettings matrix, int score) =>
        score >= matrix.CriticalFrom ? RiskLevels.Critical
        : score >= matrix.HighFrom ? RiskLevels.High
        : score >= matrix.MediumFrom ? RiskLevels.Medium
        : RiskLevels.Low;

    /// <summary>Problems that stop the matrix from being saved. Fields are those a condition of any product can read.</summary>
    public static IReadOnlyList<string> Validate(RiskMatrixSettings? matrix)
    {
        var problems = new List<string>();
        if (matrix is null)
        {
            return problems;
        }

        if (!(1 <= matrix.MediumFrom && matrix.MediumFrom < matrix.HighFrom && matrix.HighFrom < matrix.CriticalFrom && matrix.CriticalFrom <= 25))
        {
            problems.Add("risk bands must rise: 1 <= medium < high < critical <= 25");
        }

        if (matrix.All.Count > RiskMatrixSettings.MaxCriteria)
        {
            problems.Add($"at most {RiskMatrixSettings.MaxCriteria} risk criteria");
        }

        if (matrix.All.Select(c => c.Id).Distinct(StringComparer.Ordinal).Count() != matrix.All.Count)
        {
            problems.Add("risk criterion ids must be unique");
        }

        foreach (var criterion in matrix.All)
        {
            var label = $"risk criterion '{criterion.Id}'";
            if (string.IsNullOrWhiteSpace(criterion.Id) || criterion.Id.Length > 40 || !criterion.Id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
            {
                problems.Add($"{label}: id is 1 to 40 letters, digits, '-' or '_'");
            }

            if (string.IsNullOrWhiteSpace(criterion.Name) || criterion.Name.Length > 120)
            {
                problems.Add($"{label}: name is 1 to 120 characters");
            }

            if (!RiskAxes.All.Contains(criterion.Axis))
            {
                problems.Add($"{label}: axis is likelihood or severity");
            }

            if (criterion.Score is < 1 or > 5)
            {
                problems.Add($"{label}: score is 1 to 5");
            }

            if (criterion.When is null || criterion.When.RuleCount() == 0)
            {
                problems.Add($"{label}: a condition is required");
                continue;
            }

            problems.AddRange(ConditionEvaluator.Validate(criterion.When, FactType).Select(p => $"{label}: {p}"));
        }

        return problems;
    }

    /// <summary>The fields a country-wide criterion may read: those of every case, and answers as text.</summary>
    public static string? FactType(string field) =>
        field.StartsWith(WorkflowFacts.AnswerPrefix, StringComparison.Ordinal) && field.Length > WorkflowFacts.AnswerPrefix.Length
            ? FactTypes.Text
            : field is HttpFacts.ProductCode ? FactTypes.Text
            : field.StartsWith(WorkflowFacts.HttpPrefix, StringComparison.Ordinal) || field.StartsWith(WorkflowFacts.RiskPrefix, StringComparison.Ordinal) ? null
            : WorkflowFacts.TypeOf(field, new WorkflowDefinition([]), null);
}
