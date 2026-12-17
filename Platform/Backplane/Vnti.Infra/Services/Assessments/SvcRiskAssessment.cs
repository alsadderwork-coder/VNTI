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

    public async Task<RiskResult?> AssessAsync(DestinationApplication application, IReadOnlyDictionary<string, string?> facts, CancellationToken cancellationToken)
    {
        var matrix = (await settings.GetAsync(cancellationToken)).Body.Risk;
        if (matrix?.Criteria is not { Count: > 0 })
        {
            return null;
        }

        var result = RiskEvaluator.Evaluate(matrix, facts);
        application.RiskLevel = result.Level;
        application.RiskLikelihood = result.Likelihood;
        application.RiskSeverity = result.Severity;
        application.RiskJson = JsonSerializer.Serialize(result.Matched, Json);
        application.RiskAssessedAt = timeProvider.GetUtcNow();
        return result;
    }
}
