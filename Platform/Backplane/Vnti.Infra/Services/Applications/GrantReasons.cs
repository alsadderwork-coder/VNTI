using Vnti.Core.Services.Assessments;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Catalogue;
using Vnti.Infra.Services.Settings;

namespace Vnti.Infra.Services.Applications;

/// <summary>
/// ADR-092: the reason "Grant" opens with. Only a case with nothing against it gets one, so an officer never confirms "all
/// requirements are met" about a case where a check failed or did not complete, a rule is not met, or a hit is open or true.
/// </summary>
public static class GrantReasons
{
    private static readonly string[] Passing = [ActivityResults.Passed, ActivityResults.Skipped, ActivityResults.Requested, CheckResultCodes.Clear];

    /// <returns>The code of a grant reason of this country's list, or null: the officer chooses.</returns>
    public static string? Preselected(CaseHandlingSettings handling, IReadOnlyCollection<ExternalCheck> checks, IReadOnlyCollection<AssessmentFinding> findings, IReadOnlyCollection<ScreeningHit> hits)
    {
        ArgumentNullException.ThrowIfNull(handling);
        if (!handling.PreselectGrantReason || !Clean(checks, findings, hits))
        {
            return null;
        }

        var reasons = handling.Reasons.Where(r => r.Outcome == DecisionReason.Grant).ToList();
        return (reasons.FirstOrDefault(r => r.Code == DecisionReason.CriteriaMet) ?? reasons.FirstOrDefault())?.Code;
    }

    private static bool Clean(IReadOnlyCollection<ExternalCheck> checks, IReadOnlyCollection<AssessmentFinding> findings, IReadOnlyCollection<ScreeningHit> hits)
    {
        if (hits.Any(h => h.Status is not ScreeningHitStatus.FalsePositive))
        {
            return false;
        }

        // The latest result of each check counts; a possible match every hit of which was cleared counts as passed.
        var cleared = hits.Count > 0;
        if (checks.GroupBy(c => c.CheckKind).Select(g => g.MaxBy(c => c.CompletedAt)!)
            .Any(c => c.Status != CheckStatus.Completed || !(Passing.Contains(c.ResultCode) || (c.CheckKind == CheckKinds.Screening && cleared))))
        {
            return false;
        }

        var round = findings.Count == 0 ? 0 : findings.Max(f => f.Round);
        return findings.Where(f => f.Round == round).All(f => f.Outcome == FindingOutcome.Satisfied);
    }
}
