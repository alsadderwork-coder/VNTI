using Vnti.Core.Services.Assessments;
using Vnti.Core.Services.Catalogue;

namespace Vnti.UnitTests.Assessments;

/// <summary>ADR-055: the AMAN-style matrix builder: size, painted cells, cell criteria and the worst-cell method.</summary>
public sealed class RiskMatrixBuilderTests
{
    private static ConditionGroup When(string field, string value) => new(Rules: [new ConditionRule(field, ConditionOperators.EqualTo, value)]);

    private static readonly Dictionary<string, string?> BothMatch = new() { ["applicant.firstVisit"] = "true", ["application.firstApproved"] = "false" };

    private static IReadOnlyList<string> Paint(int size, Func<int, int, string> level) =>
        [.. Enumerable.Range(1, size).SelectMany(l => Enumerable.Range(1, size).Select(s => level(l, s)))];

    [Fact]
    public void Painted_cells_win_over_the_bands()
    {
        var matrix = new RiskMatrixSettings(
            [new RiskCriterion("first", "First visit", RiskAxes.Cell, 0, When("applicant.firstVisit", "true"), Likelihood: 2, Severity: 3)],
            Size: 3,
            MediumFrom: 3,
            HighFrom: 6,
            CriticalFrom: 9,
            Cells: Paint(3, (l, s) => l + s >= 5 ? RiskLevels.High : RiskLevels.Low));
        Assert.Empty(RiskEvaluator.Validate(matrix));

        var result = RiskEvaluator.Evaluate(matrix, BothMatch);
        Assert.Equal((RiskLevels.High, 2, 3), (result.Level, result.Likelihood, result.Severity));
        Assert.Equal(RiskLevels.High, matrix.LevelAt(2, 3));
        Assert.Equal(RiskLevels.Low, matrix.LevelAt(1, 3));

        // ADR-090: the grid kept with a case holds the level of every cell, likelihood by likelihood.
        var grid = RiskGrid.Of(matrix);
        Assert.Equal(3, grid.Size);
        Assert.Equal(matrix.Cells, grid.Cells);
        Assert.Equal(25, RiskGrid.Of(RiskMatrixSettings.Empty).Cells.Count);
    }

    [Fact]
    public void Worst_cell_takes_the_worst_single_criterion_like_aman()
    {
        IReadOnlyList<RiskCriterion> criteria =
        [
            new("likely", "Likely but minor", RiskAxes.Cell, 0, When("applicant.firstVisit", "true"), Likelihood: 5, Severity: 1),
            new("severe", "Severe but rare", RiskAxes.Cell, 0, When("application.firstApproved", "false"), Likelihood: 1, Severity: 4),
        ];

        var axes = RiskEvaluator.Evaluate(new RiskMatrixSettings(criteria), BothMatch);
        Assert.Equal((5, 4, RiskLevels.Critical), (axes.Likelihood, axes.Severity, axes.Level));

        var worst = RiskEvaluator.Evaluate(new RiskMatrixSettings(criteria, Method: RiskMethods.WorstCell), BothMatch);
        Assert.Equal((5, 1, RiskLevels.Medium), (worst.Likelihood, worst.Severity, worst.Level));
        Assert.Equal(2, worst.Matched.Count);
    }

    [Fact]
    public void Validation_keeps_the_matrix_consistent()
    {
        Assert.Contains(RiskEvaluator.Validate(new RiskMatrixSettings(Size: 6)), p => p.Contains("3 to 5", StringComparison.Ordinal));
        Assert.Contains(RiskEvaluator.Validate(new RiskMatrixSettings(Size: 3)), p => p.Contains("<= 9", StringComparison.Ordinal));
        Assert.Contains(RiskEvaluator.Validate(new RiskMatrixSettings(Cells: [RiskLevels.Low])), p => p.Contains("25 levels", StringComparison.Ordinal));
        Assert.Contains(RiskEvaluator.Validate(new RiskMatrixSettings(Cells: Paint(5, (l, s) => l == 5 && s == 5 ? RiskLevels.Low : RiskLevels.High))), p => p.Contains("lower than a less risky cell", StringComparison.Ordinal));
        Assert.Contains(RiskEvaluator.Validate(new RiskMatrixSettings(LikelihoodLabels: ["Rare"])), p => p.Contains("likelihood labels", StringComparison.Ordinal));
        Assert.Contains(RiskEvaluator.Validate(new RiskMatrixSettings([new RiskCriterion("c", "Cell", RiskAxes.Cell, 0, When("applicant.firstVisit", "true"), Likelihood: 6, Severity: 1)])), p => p.Contains("a cell criterion", StringComparison.Ordinal));
        Assert.Contains(RiskEvaluator.Validate(new RiskMatrixSettings(Method: "average")), p => p.Contains("axes or worstCell", StringComparison.Ordinal));
    }

    [Fact]
    public void A_grant_ceiling_compares_levels_in_order()
    {
        Assert.True(RiskLevels.Above(RiskLevels.High, RiskLevels.Medium));
        Assert.False(RiskLevels.Above(RiskLevels.Medium, RiskLevels.Medium));
        Assert.False(RiskLevels.Above(RiskLevels.Critical, null));
        Assert.False(RiskLevels.Above(null, RiskLevels.Low));
    }
}
