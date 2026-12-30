using Vnti.Core.Services.Catalogue;

namespace Vnti.Core.Services.Assessments;

/// <summary>ADR-049 decision 5: the axis a risk criterion scores.</summary>
public static class RiskAxes
{
    public const string Likelihood = "likelihood";
    public const string Severity = "severity";

    /// <summary>ADR-055: AMAN's placement; the criterion names a cell, both its likelihood and its severity.</summary>
    public const string Cell = "cell";

    public static readonly IReadOnlyList<string> All = [Likelihood, Severity, Cell];
}

/// <summary>Risk levels, lowest first.</summary>
public static class RiskLevels
{
    public const string Low = "low";
    public const string Medium = "medium";
    public const string High = "high";
    public const string Critical = "critical";

    public static readonly IReadOnlyList<string> All = [Low, Medium, High, Critical];

    /// <summary>0 for low up to 3 for critical; -1 for an unknown level.</summary>
    public static int Rank(string? level) => level is null ? -1 : All.ToList().IndexOf(level);

    /// <summary>True when <paramref name="level"/> is above <paramref name="limit"/>. No limit means no ceiling.</summary>
    public static bool Above(string? level, string? limit) => limit is not null && Rank(level) > Rank(limit);
}

/// <summary>ADR-055: how matched criteria combine (AMAN takes the worst single criterion).</summary>
public static class RiskMethods
{
    /// <summary>Each axis takes its highest matched score; the level is that likelihood by that severity (ADR-049).</summary>
    public const string Axes = "axes";

    /// <summary>The case takes the cell of the worst matched criterion, as AMAN's risk assessment block does.</summary>
    public const string WorstCell = "worstCell";

    public static readonly IReadOnlyList<string> All = [Axes, WorstCell];
}

/// <summary>
/// One criterion: when its condition matches, its axis scores at least <see cref="Score"/> (1 to the matrix size). A
/// criterion on <see cref="RiskAxes.Cell"/> names both <see cref="Likelihood"/> and <see cref="Severity"/> instead
/// (ADR-055, AMAN's placement). <see cref="Message"/> and <see cref="MessageAr"/> are shown to the officer.
/// </summary>
public sealed record RiskCriterion(string Id, string Name, string Axis, int Score, ConditionGroup When, int? Likelihood = null, int? Severity = null, string? Category = null, string? Message = null, string? MessageAr = null)
{
    public int LikelihoodScore => Axis == RiskAxes.Cell ? Likelihood ?? 1 : Axis == RiskAxes.Likelihood ? Score : 1;

    public int SeverityScore => Axis == RiskAxes.Cell ? Severity ?? 1 : Axis == RiskAxes.Severity ? Score : 1;
}

/// <summary>
/// A country's risk matrix (ADR-049 decision 5, after AMAN's likelihood by severity matrix). Each axis takes the
/// highest score of the criteria that match, 1 when none does; the level is likelihood times severity, in the
/// bands the country sets. The level is the country's own: it never travels to another country or the traveller.
/// ADR-055 (AMAN's matrix builder): a size of 3 to 5, named likelihood and severity steps, a level painted on each cell
/// (when <see cref="Cells"/> is set it wins over the bands), and how matched criteria combine.
/// </summary>
/// <param name="Cells">Size times size levels, row by row: likelihood 1 first, severity 1 to size within a row.</param>
public sealed record RiskMatrixSettings(
    IReadOnlyList<RiskCriterion>? Criteria = null,
    int MediumFrom = 5,
    int HighFrom = 10,
    int CriticalFrom = 17,
    int Size = 5,
    IReadOnlyList<string>? LikelihoodLabels = null,
    IReadOnlyList<string>? SeverityLabels = null,
    IReadOnlyList<string>? Cells = null,
    string? Method = null)
{
    public const int MaxCriteria = 50;
    public const int MinSize = 3;
    public const int MaxSize = 5;

    public static readonly RiskMatrixSettings Empty = new([]);

    public IReadOnlyList<RiskCriterion> All => Criteria ?? [];

    public string Combine => Method ?? RiskMethods.Axes;

    /// <summary>The level of one cell, from the painted cells or else from the bands.</summary>
    public string LevelAt(int likelihood, int severity)
    {
        var l = Math.Clamp(likelihood, 1, Size);
        var s = Math.Clamp(severity, 1, Size);
        return Cells is { } cells && cells.Count == Size * Size ? cells[((l - 1) * Size) + s - 1] : RiskEvaluator.LevelOf(this, l * s);
    }
}

/// <summary>ADR-090: the cells of a matrix, stored with a case as they were at its assessment. Row by row: likelihood 1 first, severity 1 to size within a row.</summary>
public sealed record RiskGrid(int Size, IReadOnlyList<string> Cells, IReadOnlyList<string>? LikelihoodLabels = null, IReadOnlyList<string>? SeverityLabels = null)
{
    public static RiskGrid Of(RiskMatrixSettings matrix)
    {
        ArgumentNullException.ThrowIfNull(matrix);
        var steps = Enumerable.Range(1, matrix.Size).ToList();
        return new RiskGrid(matrix.Size, steps.SelectMany(l => steps.Select(s => matrix.LevelAt(l, s))).ToList(), matrix.LikelihoodLabels, matrix.SeverityLabels);
    }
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
        var matched = new List<(RiskCriterion Criterion, RiskMatch Match)>();
        foreach (var criterion in matrix.All)
        {
            var result = ConditionEvaluator.Evaluate(criterion.When, facts);
            if (result.Matched)
            {
                var explanation = string.IsNullOrWhiteSpace(criterion.Message) ? result.Explanation : $"{criterion.Message} ({result.Explanation})";
                matched.Add((criterion, new RiskMatch(criterion.Id, criterion.Name, criterion.Axis, criterion.Axis == RiskAxes.Cell ? criterion.LikelihoodScore * criterion.SeverityScore : criterion.Score, explanation)));
            }
        }

        int likelihood, severity;
        if (matrix.Combine == RiskMethods.WorstCell)
        {
            // AMAN: the worst single criterion decides; ties go to the higher score.
            var worst = matched.Select(m => m.Criterion)
                .OrderByDescending(c => RiskLevels.Rank(matrix.LevelAt(c.LikelihoodScore, c.SeverityScore)))
                .ThenByDescending(c => c.LikelihoodScore * c.SeverityScore)
                .FirstOrDefault();
            (likelihood, severity) = worst is null ? (1, 1) : (worst.LikelihoodScore, worst.SeverityScore);
        }
        else
        {
            likelihood = matched.Select(m => m.Criterion.LikelihoodScore).DefaultIfEmpty(1).Max();
            severity = matched.Select(m => m.Criterion.SeverityScore).DefaultIfEmpty(1).Max();
        }

        likelihood = Math.Clamp(likelihood, 1, matrix.Size);
        severity = Math.Clamp(severity, 1, matrix.Size);
        return new RiskResult(matrix.LevelAt(likelihood, severity), likelihood, severity, matched.Select(m => m.Match).ToList());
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

        if (matrix.Size is < RiskMatrixSettings.MinSize or > RiskMatrixSettings.MaxSize)
        {
            problems.Add($"the risk matrix is {RiskMatrixSettings.MinSize} to {RiskMatrixSettings.MaxSize} cells a side");
            return problems;
        }

        var top = matrix.Size * matrix.Size;
        if (!(1 <= matrix.MediumFrom && matrix.MediumFrom < matrix.HighFrom && matrix.HighFrom < matrix.CriticalFrom && matrix.CriticalFrom <= top))
        {
            problems.Add($"risk bands must rise: 1 <= medium < high < critical <= {top}");
        }

        if (!RiskMethods.All.Contains(matrix.Combine))
        {
            problems.Add("risk method is axes or worstCell");
        }

        foreach (var (name, labels) in new[] { ("likelihood", matrix.LikelihoodLabels), ("severity", matrix.SeverityLabels) })
        {
            if (labels is not null && (labels.Count != matrix.Size || labels.Any(l => string.IsNullOrWhiteSpace(l) || l.Length > 40)))
            {
                problems.Add($"{name} labels: one per step ({matrix.Size}), 1 to 40 characters each");
            }
        }

        if (matrix.Cells is { } cells)
        {
            if (cells.Count != top || cells.Any(c => !RiskLevels.All.Contains(c)))
            {
                problems.Add($"risk cells: {top} levels, each low, medium, high or critical");
            }
            else
            {
                // A riskier cell never has a lower level than a cell it dominates (more likely and as severe, or the reverse).
                for (var l = 1; l <= matrix.Size; l++)
                {
                    for (var s = 1; s <= matrix.Size; s++)
                    {
                        var here = RiskLevels.Rank(matrix.LevelAt(l, s));
                        if ((l > 1 && RiskLevels.Rank(matrix.LevelAt(l - 1, s)) > here) || (s > 1 && RiskLevels.Rank(matrix.LevelAt(l, s - 1)) > here))
                        {
                            problems.Add($"risk cell likelihood {l}, severity {s} is lower than a less risky cell next to it");
                        }
                    }
                }
            }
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
                problems.Add($"{label}: axis is likelihood, severity or cell");
            }

            if (criterion.Axis == RiskAxes.Cell)
            {
                if (criterion.Likelihood is not { } l || l < 1 || l > matrix.Size || criterion.Severity is not { } s || s < 1 || s > matrix.Size)
                {
                    problems.Add($"{label}: a cell criterion names a likelihood and a severity of 1 to {matrix.Size}");
                }
            }
            else if (criterion.Score < 1 || criterion.Score > matrix.Size)
            {
                problems.Add($"{label}: score is 1 to {matrix.Size}");
            }

            if (criterion.Category is { Length: > 40 } || criterion.Message is { Length: > 300 } || criterion.MessageAr is { Length: > 300 })
            {
                problems.Add($"{label}: category at most 40 characters, messages at most 300");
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
