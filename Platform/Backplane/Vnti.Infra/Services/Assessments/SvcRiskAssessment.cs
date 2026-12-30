using System.Text.Json;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Services.Assessments;
using Vnti.Infra.Services.Settings;

namespace Vnti.Infra.Services.Assessments;

/// <summary>
/// ADR-049 decision 5: this country's risk rules, after AMAN's risk matrix. Each criterion is a condition over the case's
/// facts with a score on one axis; the level is likelihood times severity against the country's bands. The level is
/// this country's own (never sent to another country) and only routes the case: automation never refuses on it.
/// Run on intake and again where a workflow places the risk assessment activity (with the results known by then).
/// </summary>
public sealed class SvcRiskAssessment(CountrySettingsCache settings, TimeProvider timeProvider)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Runs the country default matrix (country settings): at intake, and in a step that names no matrix.</summary>
    public async Task<RiskResult?> AssessAsync(DestinationApplication application, IReadOnlyDictionary<string, string?> facts, CancellationToken cancellationToken)
    {
        var matrix = (await settings.GetAsync(cancellationToken)).Body.Risk;
        return matrix?.Criteria is { Count: > 0 } ? Apply(application, facts, matrix, RiskMatrices.Default) : null;
    }

    /// <summary>ADR-069: runs a named library matrix; the case records which one produced its level.</summary>
    public RiskResult Assess(DestinationApplication application, IReadOnlyDictionary<string, string?> facts, RiskMatrixSettings matrix, string code, int version) =>
        Apply(application, facts, matrix, RiskMatrices.Label(code, version));

    private RiskResult Apply(DestinationApplication application, IReadOnlyDictionary<string, string?> facts, RiskMatrixSettings matrix, string label)
    {
        var result = RiskEvaluator.Evaluate(matrix, facts);
        application.RiskLevel = result.Level;
        application.RiskLikelihood = result.Likelihood;
        application.RiskSeverity = result.Severity;
        application.RiskMatrix = label;
        application.RiskJson = JsonSerializer.Serialize(result.Matched, Json);
        application.RiskGridJson = JsonSerializer.Serialize(RiskGrid.Of(matrix), Json);
        application.RiskAssessedAt = timeProvider.GetUtcNow();
        return result;
    }
}
