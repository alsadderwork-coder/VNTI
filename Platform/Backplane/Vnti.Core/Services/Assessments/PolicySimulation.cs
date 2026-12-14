using System.Globalization;
using Vnti.Core.Domain.Assessments;
using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Messaging;

namespace Vnti.Core.Services.Assessments;

/// <summary>One synthetic case: a package and check results built from the product's own rules.</summary>
public sealed record SimulationCase(string Id, string Description, AssessmentInput Input);

/// <summary>Where the workflow would send the case. A simulation never produces a refusal: only an officer refuses (FR-POL-008).</summary>
public static class SimulationRoutes
{
    public const string AutoGrantEligible = "AutoGrantEligible";
    public const string OfficerReview = "OfficerReview";
}

public sealed record SimulationResult(string CaseId, string Description, string Route, IReadOnlyList<FindingResult> Findings, string? CurrentRoute, IReadOnlyList<FindingResult>? CurrentFindings, bool Changed);

/// <summary>
/// Policy simulation before publication (FR-POL-010). Synthetic cases are derived from the rules of the
/// draft and of the current version: a baseline that meets every rule, then one variation per rule
/// input (a possible match, an unavailable service, failed or unchecked evidence, a long stay, low funds,
/// a short document validity, an ineligible nationality, an unverifiable chip, missing financial evidence).
/// Each case is evaluated against both versions so the effect of the change is visible. No real data.
/// </summary>
public static class PolicySimulation
{
    public static IReadOnlyList<SimulationResult> Run(ProductDefinition draft, ProductDefinition? current, DateTimeOffset now)
    {
        var cases = Cases(draft, current, now);
        return cases.Select(c =>
        {
            var findings = PolicyEvaluator.Evaluate(draft.Rules, c.Input with { MaxStayDays = draft.MaxStayDays });
            var route = Route(draft, findings);
            if (current is null)
            {
                return new SimulationResult(c.Id, c.Description, route, findings, null, null, false);
            }

            var currentFindings = PolicyEvaluator.Evaluate(current.Rules, c.Input with { MaxStayDays = current.MaxStayDays });
            var currentRoute = Route(current, currentFindings);
            var changed = route != currentRoute || Signature(findings) != Signature(currentFindings);
            return new SimulationResult(c.Id, c.Description, route, findings, currentRoute, currentFindings, changed);
        }).ToList();
    }

    public static string Route(ProductDefinition definition, IReadOnlyList<FindingResult> findings) =>
        definition.Workflow.Steps.Any(s => s.Type == StepTypes.AutoGrant) && PolicyEvaluator.AllSatisfied(findings.Select(f => f.Outcome))
            ? SimulationRoutes.AutoGrantEligible
            : SimulationRoutes.OfficerReview;

    public static IReadOnlyList<SimulationCase> Cases(ProductDefinition draft, ProductDefinition? current, DateTimeOffset now)
    {
        var rules = draft.Rules.Concat(current?.Rules ?? []).ToList();
        var steps = draft.Workflow.Steps.Concat(current?.Workflow.Steps ?? []).ToList();
        var checkKinds = rules.Select(r => r.Check).Concat(steps.Select(s => s.Check)).OfType<string>().Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        var evidenceKinds = rules.Where(r => r.Kind is RuleKinds.EvidencePassed or RuleKinds.ProviderAccepted).Select(r => r.Evidence).OfType<string>().Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        var location = rules.Where(r => r.Kind == RuleKinds.ProviderAccepted).SelectMany(r => r.Values ?? []).FirstOrDefault() ?? "EU";
        var assurance = rules.Select(r => r.MinAssurance).Max() ?? 2;
        var nationality = rules.Where(r => r.Kind == RuleKinds.NationalityIn).SelectMany(r => r.Values ?? []).FirstOrDefault() ?? "JOR";
        var maxStay = Math.Min(draft.MaxStayDays, current?.MaxStayDays ?? int.MaxValue);
        var stay = Math.Max(1, Math.Min(10, maxStay));
        var perDay = rules.Select(r => r.MinPerDay).Max() ?? 0m;
        var arrival = DateOnly.FromDateTime(now.UtcDateTime).AddDays(30);

        var answers = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var rule in rules)
        {
            switch (rule.Kind)
            {
                case RuleKinds.DocumentValidity when rule.Answer is not null:
                    answers[rule.Answer] = arrival.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                    break;
                case RuleKinds.MaxStay when rule.Answer is not null:
                    answers[rule.Answer] = stay.ToString(CultureInfo.InvariantCulture);
                    break;
                case RuleKinds.FundsPerDay:
                    if (rule.StayAnswer is not null)
                    {
                        answers[rule.StayAnswer] = stay.ToString(CultureInfo.InvariantCulture);
                    }

                    if (rule.Answer is not null)
                    {
                        answers[rule.Answer] = (perDay * stay * 2 + 1).ToString(CultureInfo.InvariantCulture);
                    }

                    break;
            }
        }

        EvidenceSummary Evidence(string kind, string outcome = "Passed") =>
            new(kind, outcome, 0.99m, "simulation", now.AddDays(-1), Quality: 0.95m, ProcessingLocation: location, AssuranceLevel: assurance);

        var financialCurrency = rules.Where(r => r.Kind == RuleKinds.FinancialEvidence).SelectMany(r => r.Values ?? []).FirstOrDefault() ?? draft.Currency;
        var financial = new FinancialAssertionsV1("BankStatement", "OpenBanking", true, financialCurrency,
            DateOnly.FromDateTime(now.UtcDateTime).AddMonths(-3), DateOnly.FromDateTime(now.UtcDateTime), 1_000_000m, 1_000_000m, 1_000_000m, 1_000_000m, true, 50_000m, 0.99m, [], now);

        var baseline = new SubmissionPackageV1(
            Guid.Empty, Guid.Empty, "simulation", "simulation", 0, false,
            new ApplicantData("Synthetic", "Applicant", new DateOnly(1990, 1, 1), nationality),
            new DocumentData("P", nationality, "SIM0000000", DateOnly.FromDateTime(now.UtcDateTime).AddYears(9), "Verified"),
            evidenceKinds.Select(k => Evidence(k)).ToList(),
            answers,
            Guid.Empty,
            [],
            financial);
        var checks = checkKinds.Select(k => new CheckResult(k, CheckStatus.Completed, CheckResultCodes.Clear, "simulation")).ToList();
        var input = new AssessmentInput(baseline, checks, maxStay, now, "passed");

        var cases = new List<SimulationCase> { new("baseline", current is null ? "Meets every rule" : "Meets every rule of both versions", input) };
        foreach (var kind in checkKinds)
        {
            cases.Add(new($"check-{kind}-possible-match", $"{kind}: possible match", input with { Checks = Replace(checks, kind, CheckStatus.Completed, CheckResultCodes.PossibleMatch) }));
            cases.Add(new($"check-{kind}-unavailable", $"{kind}: service unavailable", input with { Checks = Replace(checks, kind, CheckStatus.Unavailable, CheckResultCodes.Unavailable) }));
        }

        foreach (var kind in evidenceKinds)
        {
            var outcome = kind == "InjectionDetection" ? "NotChecked" : "Failed";
            cases.Add(new($"evidence-{kind}-{outcome.ToLowerInvariant()}", $"{kind} evidence {outcome}", input with { Package = baseline with { Evidence = baseline.Evidence.Select(e => e.Kind == kind ? Evidence(kind, outcome) : e).ToList() } }));
        }

        var stayAnswer = rules.FirstOrDefault(r => r.Kind == RuleKinds.MaxStay)?.Answer;
        if (stayAnswer is not null && maxStay < int.MaxValue)
        {
            cases.Add(new("stay-over-maximum", $"Stay of {maxStay + 1} days", input with { Package = baseline with { Answers = With(answers, stayAnswer, (maxStay + 1).ToString(CultureInfo.InvariantCulture)) } }));
        }

        var funds = rules.FirstOrDefault(r => r.Kind == RuleKinds.FundsPerDay);
        if (funds?.Answer is not null)
        {
            cases.Add(new("funds-below-minimum", "Declared funds below the daily minimum", input with { Package = baseline with { Answers = With(answers, funds.Answer, "1") } }));
        }

        var validity = rules.FirstOrDefault(r => r.Kind == RuleKinds.DocumentValidity);
        if (validity is not null)
        {
            cases.Add(new("document-expires-soon", "Passport expires a week after arrival", input with { Package = baseline with { Document = baseline.Document with { ExpiresOn = arrival.AddDays(7) } } }));
        }

        if (rules.Any(r => r.Kind == RuleKinds.NationalityIn))
        {
            cases.Add(new("nationality-not-listed", "Nationality outside the eligible list (XXA, stateless)", input with { Package = baseline with { Applicant = baseline.Applicant with { Nationality = "XXA" } } }));
        }

        if (rules.Any(r => r.Kind == RuleKinds.ChipVerified))
        {
            cases.Add(new("chip-unverifiable", "Chip could not be verified (no current CSCA or CRL)", input with { Package = baseline with { Document = baseline.Document with { ChipStatus = "Unverifiable" } } }));
        }

        if (rules.Any(r => r.Kind == RuleKinds.FinancialEvidence))
        {
            cases.Add(new("financial-missing", "No financial evidence disclosed", input with { Package = baseline with { Financial = null } }));
        }

        return cases;
    }

    private static List<CheckResult> Replace(IReadOnlyList<CheckResult> checks, string kind, CheckStatus status, string code) =>
        checks.Select(c => c.CheckKind == kind ? c with { Status = status, ResultCode = code } : c).ToList();

    private static Dictionary<string, string> With(IReadOnlyDictionary<string, string> answers, string key, string value) =>
        new(answers, StringComparer.Ordinal) { [key] = value };

    private static string Signature(IEnumerable<FindingResult> findings) =>
        string.Join('|', findings.OrderBy(f => f.RuleId, StringComparer.Ordinal).Select(f => $"{f.RuleId}={f.Outcome}"));
}
