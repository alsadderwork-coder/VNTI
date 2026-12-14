using Vnti.Core.Domain.Assessments;
using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Providers;

namespace Vnti.Core.Services.Assessments;

/// <summary>
/// Combines the sources of one screening run into the check result the policy reads (FR-SEC-002,
/// 005, 008). An official source that could not be consulted makes the whole check Unavailable,
/// never clear. Commercial data can raise a possible match for an officer but never a match.
/// </summary>
public static class ScreeningAggregation
{
    public const string HitMatch = "match";
    public const string HitPossibleMatch = "possibleMatch";

    public static CheckResult Combine(IReadOnlyList<ScreeningSourceStatus> sources, IReadOnlyList<ScreeningHitData> hits, string? reference)
    {
        if (sources.Count == 0 || sources.Any(s => s.Kind == ScreeningSourceKind.Official && !s.Available) || !sources.Any(s => s.Kind == ScreeningSourceKind.Official))
        {
            return new CheckResult(CheckKinds.Screening, CheckStatus.Unavailable, CheckResultCodes.Unavailable, reference);
        }

        var code = hits.Any(h => h.SourceKind == ScreeningSourceKind.Official && h.MatchType == HitMatch)
            ? CheckResultCodes.Match
            : hits.Count > 0 ? CheckResultCodes.PossibleMatch : CheckResultCodes.Clear;
        return new CheckResult(CheckKinds.Screening, CheckStatus.Completed, code, reference);
    }

    /// <summary>Stable identity of a hit across runs, to tell new or changed matches from known ones (FR-SEC-010).</summary>
    public static string Signature(string source, string listVersion, string matchType, string matchAttributes) =>
        $"{source}|{matchType}|{matchAttributes}";
}
