using System.Globalization;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Messaging;
using Vnti.Core.Services.Providers;

namespace Vnti.Core.Services.Assessments;

/// <summary>Result of one external check as the policy sees it.</summary>
public sealed record CheckResult(string CheckKind, CheckStatus Status, string ResultCode, string? Reference);

public static class CheckResultCodes
{
    public const string Clear = "clear";
    public const string PossibleMatch = "possibleMatch";
    public const string Match = "match";
    public const string Unavailable = "unavailable";
}

/// <summary>Everything the policy may look at: the disclosed package and the external check results.</summary>
/// <param name="ChipReverification">The destination's own re-verification of the chip evidence (FR-ID-016): passed, failed, inconclusive, or null when no chip evidence was disclosed.</param>
public sealed record AssessmentInput(SubmissionPackageV1 Package, IReadOnlyList<CheckResult> Checks, int MaxStayDays, DateTimeOffset AssessedAt = default, string? ChipReverification = null);

public sealed record FindingResult(AssessmentDimension Dimension, string RuleId, FindingOutcome Outcome, string Explanation, string? EvidenceRef);

/// <summary>
/// Evaluates the pinned policy rules into one finding per rule (ADR-008). There is no score and no
/// aggregate: callers read findings per dimension. Missing or unavailable inputs give Unknown,
/// never Satisfied (FR-SEC-008).
/// </summary>
public static class PolicyEvaluator
{
    public static IReadOnlyList<FindingResult> Evaluate(IReadOnlyList<RuleDefinition> rules, AssessmentInput input)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(input);
        return rules.Select(rule => Evaluate(rule, input)).ToList();
    }

    public static bool AllSatisfied(IEnumerable<FindingOutcome> outcomes)
    {
        var list = outcomes.ToList();
        return list.Count > 0 && list.All(o => o == FindingOutcome.Satisfied);
    }

    private static FindingResult Evaluate(RuleDefinition rule, AssessmentInput input)
    {
        var (outcome, explanation, reference) = rule.Kind switch
        {
            RuleKinds.EvidencePassed => EvidencePassed(rule, input),
            RuleKinds.ProviderAccepted => ProviderAccepted(rule, input.Package),
            RuleKinds.ChipVerified => ChipVerified(input),
            RuleKinds.CheckClear => CheckClear(rule, input.Checks),
            RuleKinds.ActivityPassed => ActivityPassed(rule, input.Checks),
            RuleKinds.FundsPerDay => FundsPerDay(rule, input.Package),
            RuleKinds.DocumentValidity => DocumentValidity(rule, input.Package),
            RuleKinds.MaxStay => MaxStay(rule, input),
            RuleKinds.NationalityIn => NationalityIn(rule, input.Package),
            RuleKinds.FinancialEvidence => FinancialEvidence(rule, input.Package),
            _ => (FindingOutcome.Unknown, $"rule kind '{rule.Kind}' is not supported by this runtime", null),
        };
        return new FindingResult(rule.Dimension, rule.Id, outcome, explanation, reference);
    }

    private static (FindingOutcome, string, string?) EvidencePassed(RuleDefinition rule, AssessmentInput input)
    {
        var evidence = input.Package.Evidence.Where(e => e.Kind == rule.Evidence).OrderByDescending(e => e.ObservedAt).FirstOrDefault();
        if (evidence is null)
        {
            return (FindingOutcome.Unknown, $"no {rule.Evidence} evidence was disclosed", null);
        }

        var reference = $"{evidence.Provider}@{evidence.ObservedAt:O}";

        // FR-BIO-006: evidence older than the destination accepts needs reverification, not a refusal.
        if (rule.MaxAgeDays is { } maxAge && input.AssessedAt != default && input.AssessedAt - evidence.ObservedAt > TimeSpan.FromDays(maxAge))
        {
            return (FindingOutcome.ReviewRequired, $"{rule.Evidence} evidence is older than {maxAge} days; reverification needed", reference);
        }

        return evidence.Outcome switch
        {
            // FR-BIO-007: low quality goes to a human or a retry, never straight to a failure.
            "Passed" when rule.MinQuality is { } required && evidence.Quality is null =>
                (FindingOutcome.ReviewRequired, string.Create(CultureInfo.InvariantCulture, $"the provider did not report the {rule.Evidence} capture quality; the rule asks for at least {required}"), reference),
            "Passed" when rule.MinQuality is { } minQuality && evidence.Quality < minQuality =>
                (FindingOutcome.ReviewRequired, string.Create(CultureInfo.InvariantCulture, $"{rule.Evidence} capture quality {evidence.Quality} is below the required {minQuality}"), reference),
            "Passed" when rule.MinConfidence is { } min && (evidence.Confidence ?? 0m) < min =>
                (FindingOutcome.ReviewRequired, $"{rule.Evidence} passed with confidence {evidence.Confidence} below the required {min}", reference),
            "Passed" => (FindingOutcome.Satisfied, $"{rule.Evidence} passed", reference),
            "Failed" when rule.Evidence is "Liveness" or "InjectionDetection" =>
                (FindingOutcome.ReviewRequired, $"{rule.Evidence} failed: suspected spoof or injection, for an officer to examine (not treated as fraud automatically)", reference),
            "Failed" => (FindingOutcome.NotSatisfied, $"{rule.Evidence} failed", reference),
            "Inconclusive" => (FindingOutcome.ReviewRequired, $"{rule.Evidence} was inconclusive", reference),
            "NotChecked" => (FindingOutcome.Unknown, $"{rule.Evidence} was not checked by the provider; this is not a clear result", reference),
            _ => (FindingOutcome.Unknown, $"{rule.Evidence} was unavailable", reference),
        };
    }

    private static (FindingOutcome, string, string?) ProviderAccepted(RuleDefinition rule, SubmissionPackageV1 package)
    {
        // Evidence VNTI produced itself (deduplication, Passive Authentication) has no external provider to accept.
        var evidence = package.Evidence.Where(e => e.Kind != "Deduplication" && e.Provider != VntiEvidence.HomeProvider && (rule.Evidence is null || e.Kind == rule.Evidence)).ToList();
        if (evidence.Count == 0)
        {
            return (FindingOutcome.Unknown, "no provider evidence was disclosed", null);
        }

        var problems = new List<string>();
        foreach (var e in evidence)
        {
            if (e.ProcessingLocation is null || !rule.Values!.Contains(e.ProcessingLocation, StringComparer.OrdinalIgnoreCase))
            {
                problems.Add($"{e.Kind} processed in {e.ProcessingLocation ?? "an undeclared location"}");
            }

            if (rule.MinAssurance is { } min && (e.AssuranceLevel ?? 0) < min)
            {
                problems.Add($"{e.Kind} from a provider with assurance level {e.AssuranceLevel ?? 0}, below {min}");
            }
        }

        return problems.Count == 0
            ? (FindingOutcome.Satisfied, $"every evidence item came from a provider processing in an accepted location ({string.Join(", ", rule.Values!)}){(rule.MinAssurance is null ? string.Empty : $" with assurance level {rule.MinAssurance} or higher")}", null)
            : (FindingOutcome.ReviewRequired, $"provider not accepted by this destination: {string.Join("; ", problems)}; an officer may verify identity manually (FR-ID-008)", null);
    }

    private static (FindingOutcome, string, string?) ChipVerified(AssessmentInput input) => (input.Package.Document.ChipStatus, input.ChipReverification) switch
    {
        ("Verified", "passed") => (FindingOutcome.Satisfied, "chip Passive Authentication verified by VNTI and re-verified by this destination against the same CSCA trust material", null),
        ("Verified", "failed") => (FindingOutcome.ReviewRequired, "the home service verified the chip but this destination's re-verification failed; an officer must examine the chip evidence", null),
        ("Verified", "inconclusive") => (FindingOutcome.ReviewRequired, "the home service verified the chip but this destination could not re-verify it (trust material or CRL not current)", null),
        ("Verified", _) => (FindingOutcome.Satisfied, "chip Passive Authentication verified against the issuing country's CSCA", null),
        ("Failed", _) => (FindingOutcome.NotSatisfied, "chip Passive Authentication failed", null),
        (var status, _) => (FindingOutcome.ReviewRequired, $"chip status {status}: not a failure, needs a human check (FR-ID-015)", null),
    };

    private static (FindingOutcome, string, string?) CheckClear(RuleDefinition rule, IReadOnlyList<CheckResult> checks)
    {
        var check = checks.LastOrDefault(c => c.CheckKind == rule.Check);
        if (check is null)
        {
            return (FindingOutcome.Unknown, $"{rule.Check} check has not run", null);
        }

        if (check.Status == CheckStatus.Unavailable)
        {
            return (FindingOutcome.Unknown, $"{rule.Check} service was unavailable; this is not a clear result", check.Reference);
        }

        return check.ResultCode switch
        {
            CheckResultCodes.Clear => (FindingOutcome.Satisfied, $"{rule.Check}: no match", check.Reference),
            CheckResultCodes.PossibleMatch => (FindingOutcome.ReviewRequired, $"{rule.Check}: possible match to be resolved by an officer", check.Reference),
            CheckResultCodes.Match => (FindingOutcome.NotSatisfied, $"{rule.Check}: match", check.Reference),
            _ => (FindingOutcome.Unknown, $"{rule.Check}: unrecognised result '{check.ResultCode}'", check.Reference),
        };
    }

    /// <summary>
    /// The latest result of a workflow activity. Screening and SLTD keep their own result codes; an
    /// activity that has not run or was unavailable is Unknown, never a clear result.
    /// </summary>
    private static (FindingOutcome, string, string?) ActivityPassed(RuleDefinition rule, IReadOnlyList<CheckResult> checks)
    {
        if (rule.Check is Catalogue.CheckKinds.Screening or Catalogue.CheckKinds.Sltd)
        {
            return CheckClear(rule, checks);
        }

        var check = checks.LastOrDefault(c => c.CheckKind == rule.Check);
        if (check is null)
        {
            return (FindingOutcome.Unknown, $"{rule.Check} has not run", null);
        }

        if (check.Status == CheckStatus.Unavailable)
        {
            return (FindingOutcome.Unknown, $"{rule.Check} was unavailable; this is not a passed result", check.Reference);
        }

        return check.ResultCode switch
        {
            Catalogue.ActivityResults.Passed => (FindingOutcome.Satisfied, $"{rule.Check}: passed", check.Reference),
            Catalogue.ActivityResults.Review => (FindingOutcome.ReviewRequired, $"{rule.Check}: needs an officer", check.Reference),
            Catalogue.ActivityResults.Failed => (FindingOutcome.NotSatisfied, $"{rule.Check}: failed", check.Reference),
            _ => (FindingOutcome.Unknown, $"{rule.Check}: unrecognised result '{check.ResultCode}'", check.Reference),
        };
    }

    /// <summary>
    /// FR-FIN: affordability from VNTI-derived assertions. Any validation issue or low extraction
    /// confidence goes to an officer; OCR never establishes authenticity (FR-FIN-010), so a product that
    /// accepts only verified sources sends OCR evidence to review. Shortfall is NotSatisfied, which never
    /// refuses on its own (auto-grant only).
    /// </summary>
    private static (FindingOutcome, string, string?) FinancialEvidence(RuleDefinition rule, SubmissionPackageV1 package)
    {
        if (package.Financial is not { } financial || financial.AverageBalance is null)
        {
            return (FindingOutcome.Unknown, "no financial evidence was disclosed", null);
        }

        var reference = $"{financial.Method ?? "financial"}@{financial.AnalysedAt:O}";
        if (financial.Issues is { Count: > 0 } issues)
        {
            return (FindingOutcome.ReviewRequired, $"financial evidence has validation issues for an officer: {string.Join(", ", issues)}", reference);
        }

        if (rule.MinConfidence is { } minConfidence && (financial.MinFieldConfidence ?? 0m) < minConfidence)
        {
            return (FindingOutcome.ReviewRequired, $"extraction confidence {financial.MinFieldConfidence} is below {minConfidence}", reference);
        }

        if (rule.VerifiedSourceOnly == true && financial.SourceVerified != true)
        {
            return (FindingOutcome.ReviewRequired, "this destination accepts only bank-verified sources; document extraction (OCR) does not establish authenticity", reference);
        }

        if (rule.Values is { Count: > 0 } currencies && !currencies.Contains(financial.Currency ?? string.Empty, StringComparer.OrdinalIgnoreCase))
        {
            return (FindingOutcome.ReviewRequired, $"balances are in {financial.Currency ?? "an unknown currency"}; an officer converts and assesses", reference);
        }

        if (!TryNumber(package, rule.StayAnswer, out var days) || days <= 0)
        {
            return (FindingOutcome.Unknown, "length of stay missing", reference);
        }

        var needed = rule.MinPerDay!.Value * days;
        var average = financial.AverageBalance.Value;
        var source = financial.SourceVerified == true ? "bank-verified" : "extracted by OCR, authenticity not established";
        return average >= needed
            ? (FindingOutcome.Satisfied, $"average balance {average} {financial.Currency} ({source}) covers {needed} for {days} days", reference)
            : (FindingOutcome.NotSatisfied, $"average balance {average} {financial.Currency} ({source}) is below {needed} for {days} days", reference);
    }

    private static (FindingOutcome, string, string?) FundsPerDay(RuleDefinition rule, SubmissionPackageV1 package)
    {
        if (!TryNumber(package, rule.Answer, out var funds) || !TryNumber(package, rule.StayAnswer, out var days) || days <= 0)
        {
            return (FindingOutcome.Unknown, "declared funds or length of stay missing", null);
        }

        var perDay = decimal.Round(funds / days, 2);
        return perDay >= rule.MinPerDay
            ? (FindingOutcome.Satisfied, $"declared funds {perDay} per day meet the minimum {rule.MinPerDay}", null)
            : (FindingOutcome.NotSatisfied, $"declared funds {perDay} per day are below the minimum {rule.MinPerDay}", null);
    }

    private static (FindingOutcome, string, string?) DocumentValidity(RuleDefinition rule, SubmissionPackageV1 package)
    {
        if (rule.Answer is null || !package.Answers.TryGetValue(rule.Answer, out var raw)
            || !DateOnly.TryParseExact(raw, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var arrival))
        {
            return (FindingOutcome.Unknown, "intended arrival date missing", null);
        }

        var required = arrival.AddMonths(rule.MinMonths ?? 0);
        return package.Document.ExpiresOn >= required
            ? (FindingOutcome.Satisfied, $"document valid until {package.Document.ExpiresOn:yyyy-MM-dd}, at least {rule.MinMonths} months after arrival", null)
            : (FindingOutcome.NotSatisfied, $"document expires {package.Document.ExpiresOn:yyyy-MM-dd}, less than {rule.MinMonths} months after arrival", null);
    }

    private static (FindingOutcome, string, string?) MaxStay(RuleDefinition rule, AssessmentInput input)
    {
        if (!TryNumber(input.Package, rule.Answer, out var days))
        {
            return (FindingOutcome.Unknown, "length of stay missing", null);
        }

        return days <= input.MaxStayDays
            ? (FindingOutcome.Satisfied, $"stay of {days} days within the maximum {input.MaxStayDays}", null)
            : (FindingOutcome.NotSatisfied, $"stay of {days} days exceeds the maximum {input.MaxStayDays}", null);
    }

    private static (FindingOutcome, string, string?) NationalityIn(RuleDefinition rule, SubmissionPackageV1 package) =>
        rule.Values!.Contains(package.Applicant.Nationality, StringComparer.OrdinalIgnoreCase)
            ? (FindingOutcome.Satisfied, $"nationality {package.Applicant.Nationality} is eligible", null)
            : (FindingOutcome.ReviewRequired, $"nationality {package.Applicant.Nationality} is not in the eligible list; officer review", null);

    private static bool TryNumber(SubmissionPackageV1 package, string? answer, out decimal value)
    {
        value = 0;
        return answer is not null && package.Answers.TryGetValue(answer, out var raw)
            && decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out value);
    }
}
