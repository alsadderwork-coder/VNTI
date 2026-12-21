using System.Globalization;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Assessments;

namespace Vnti.Core.Services.Catalogue;

/// <summary>
/// What the author decides for a dry run (ADR-038 C8): the result of each activity, each HTTP step's status and
/// outputs, the officer's decision and which waits time out. Anything not given takes the favourable default.
/// </summary>
public sealed record DryRunScript(
    string CaseId = "baseline",
    bool FirstVisit = false,
    bool Expedited = false,
    IReadOnlyDictionary<string, string>? Activities = null,
    IReadOnlyDictionary<string, int>? HttpStatus = null,
    IReadOnlyDictionary<string, string>? HttpOutputs = null,
    string HumanOutcome = HumanOutcomes.Grant,
    IReadOnlyList<string>? TimedOut = null,
    string? TripMode = null);

public sealed record DryRunStep(int Order, string StepId, string Type, string Outcome, string? Detail);

public sealed record DryRunResult(string Status, IReadOnlyList<DryRunStep> Steps, IReadOnlyList<FindingResult> Findings, IReadOnlyDictionary<string, string?> Facts);

/// <summary>
/// Runs a workflow against a synthetic case entirely in memory: nothing is written, no provider or connection is
/// called, no message leaves the node. Activities and HTTP steps return what the script says; policy rules and
/// conditions are evaluated for real, so the route shown is the route the definition would take. With a trip mode in the
/// script (ADR-041, O15) a completed run is reopened at the trip entry, as a declared trip reopens a granted case.
/// </summary>
public static class WorkflowDryRun
{
    public const string Completed = "completed";
    public const string Refused = "refused";
    public const string Failed = "failed";
    private const int MaxSteps = 200;

    public static DryRunResult Run(ProductDefinition definition, SimulationCase synthetic, DryRunScript script, DateTimeOffset now)
    {
        var workflow = definition.Workflow;
        var steps = new List<DryRunStep>();
        var package = synthetic.Input.Package;
        if (script.FirstVisit)
        {
            package = package with { Applicant = package.Applicant with { VettingBasis = Vnti.Core.Domain.Constants.VettingBases.FirstVisit } };
        }

        var facts = WorkflowFacts.FromPackage(package, "DRY-RUN", "dry-run", 0, script.Expedited, false, DateOnly.FromDateTime(now.UtcDateTime));
        var checks = new List<CheckResult>(synthetic.Input.Checks);
        IReadOnlyList<FindingResult> findings = [];
        var timedOut = (script.TimedOut ?? []).ToHashSet(StringComparer.Ordinal);

        void Log(WorkflowStep step, string outcome, string? detail) => steps.Add(new DryRunStep(steps.Count + 1, step.Id, step.Type, outcome, detail));

        // Runs one step that may sit in a parallel branch; returns the next step id.
        string? Work(WorkflowStep step)
        {
            switch (step.Type)
            {
                case StepTypes.Activity or StepTypes.ExternalCheck:
                    var activity = step.ActivityName ?? string.Empty;
                    var result = script.Activities?.GetValueOrDefault(activity) ?? Default(activity);
                    checks.RemoveAll(c => c.CheckKind == activity);
                    checks.Add(new CheckResult(activity, result == "unavailable" ? CheckStatus.Unavailable : CheckStatus.Completed, result, "dry-run"));
                    facts[WorkflowFacts.ActivityPrefix + activity] = result;
                    if (activity == WorkflowActivities.RequestInformation)
                    {
                        facts[$"{WorkflowFacts.InformationPrefix}{step.Id}.result"] = result;
                    }

                    Log(step, result, "scripted result");
                    return step.Next;
                case StepTypes.Http:
                    var status = script.HttpStatus?.GetValueOrDefault(step.Id) ?? 200;
                    var success = step.Http?.SuccessCodes is { Count: > 0 } codes ? codes.Contains(status) : status is >= 200 and < 300;
                    facts[$"{WorkflowFacts.HttpPrefix}{step.Id}.status"] = status.ToString(CultureInfo.InvariantCulture);
                    facts[$"{WorkflowFacts.HttpPrefix}{step.Id}.result"] = success ? ActivityResults.Passed : ActivityResults.Failed;
                    foreach (var output in step.Http?.Outputs ?? [])
                    {
                        if (script.HttpOutputs?.GetValueOrDefault($"{step.Id}.{output.Name}") is { } value)
                        {
                            facts[$"{WorkflowFacts.HttpPrefix}{step.Id}.{output.Name}"] = value;
                        }
                    }

                    Log(step, success ? ActivityResults.Passed : ActivityResults.Failed, $"not called; scripted status {status}");
                    return step.Next;
                case StepTypes.Notification:
                    Log(step, "not sent", step.Notification?.Message);
                    return step.Next;
                case StepTypes.Timer:
                    Log(step, "fired", $"after {step.Minutes} minutes");
                    return step.Next;
                case StepTypes.WaitForEvent:
                    if (timedOut.Contains(step.Id) && step.OnTimeout is not null)
                    {
                        Log(step, "timed out", $"after {step.TimeoutMinutes} minutes");
                        return step.OnTimeout;
                    }

                    Log(step, "signalled", step.Event);
                    return step.Next;
                default:
                    return null;
            }
        }

        DryRunResult Loop(WorkflowStep? current)
        {
            for (var i = 0; i < MaxSteps && current is not null; i++)
            {
                string? next;
                switch (current.Type)
                {
                    case StepTypes.Activity or StepTypes.ExternalCheck or StepTypes.Http or StepTypes.Notification or StepTypes.Timer or StepTypes.WaitForEvent:
                        next = Work(current);
                        break;
                    case StepTypes.Parallel:
                        foreach (var start in current.Branches ?? [])
                        {
                            var at = start;
                            for (var j = 0; j < MaxSteps && at is not null && at != current.Join; j++)
                            {
                                at = Work(workflow.Get(at));
                            }
                        }

                        Log(current, "joined", $"every branch reached {current.Join}");
                        next = current.Join;
                        break;
                    case StepTypes.Policy:
                        findings = PolicyEvaluator.Evaluate(definition.Rules, synthetic.Input with { Package = package, Checks = checks, MaxStayDays = definition.MaxStayDays, AssessedAt = now });
                        facts[WorkflowFacts.AllSatisfied] = PolicyEvaluator.AllSatisfied(findings.Select(f => f.Outcome)) ? "true" : "false";
                        foreach (var dimension in findings.GroupBy(f => f.Dimension))
                        {
                            facts[WorkflowFacts.FindingPrefix + dimension.Key] = dimension.Select(f => f.Outcome).OrderByDescending(Severity).First().ToString();
                        }

                        Log(current, "evaluated", string.Join(", ", findings.GroupBy(f => f.Outcome).Select(g => $"{g.Key}: {g.Count()}")));
                        next = current.Next;
                        break;
                    case StepTypes.Branch:
                        (next, var why) = WorkflowBranching.Choose(current, facts);
                        Log(current, next == current.Else ? "else" : "case", why);
                        break;
                    case StepTypes.HumanTask:
                        var allowed = WorkflowBranching.AllowedOutcomes(current, facts);
                        var outcome = allowed.Contains(script.HumanOutcome) ? script.HumanOutcome : null;
                        if (outcome is null)
                        {
                            Log(current, "not allowed", $"'{script.HumanOutcome}' is not allowed here; allowed: {string.Join(", ", allowed)}");
                            return new DryRunResult(Failed, steps, findings, facts);
                        }

                        Log(current, outcome, $"officer ({current.Role}) decides; allowed: {string.Join(", ", allowed)}");
                        if (outcome == HumanOutcomes.Refuse)
                        {
                            return new DryRunResult(Refused, steps, findings, facts);
                        }

                        next = outcome == HumanOutcomes.RequestInformation ? current.Id : current.Next;
                        if (outcome == HumanOutcomes.RequestInformation)
                        {
                            // The applicant answers and the task opens again; the dry run then grants.
                            Log(current, HumanOutcomes.Grant, "after the applicant answered");
                            next = current.Next;
                        }

                        break;
                    case StepTypes.AutoGrant:
                        if (PolicyEvaluator.AllSatisfied(findings.Select(f => f.Outcome)) && findings.Count > 0)
                        {
                            Log(current, "granted", "every finding Satisfied");
                            next = current.Next;
                        }
                        else
                        {
                            var human = workflow.Steps.FirstOrDefault(s => s.Type == StepTypes.HumanTask);
                            Log(current, "blocked", "not every finding is Satisfied; routed to an officer");
                            next = human?.Id;
                        }

                        break;
                    case StepTypes.End:
                        Log(current, Completed, null);
                        return new DryRunResult(Completed, steps, findings, facts);
                    default:
                        Log(current, Failed, $"step type {current.Type} cannot run (blocks are copied in on submit)");
                        return new DryRunResult(Failed, steps, findings, facts);
                }

                current = next is null ? null : workflow.Steps.FirstOrDefault(s => s.Id == next);
            }

            return new DryRunResult(Failed, steps, findings, facts);
        }

        var main = Loop(workflow.Steps.Count == 0 ? null : workflow.First);
        if (script.TripMode is not { } mode || workflow.TripEntry is not { } entry || main.Status != Completed)
        {
            return main;
        }

        facts[WorkflowFacts.TripMode] = WorkflowFacts.TripModes.Contains(mode) ? mode : "air";
        steps.Add(new DryRunStep(steps.Count + 1, entry, "trip", "reopened", $"declared trip by {facts[WorkflowFacts.TripMode]}"));
        return Loop(workflow.Get(entry));
    }

    private static string Default(string activity) => activity is WorkflowActivities.Screening or WorkflowActivities.Sltd ? CheckResultCodes.Clear
        : activity == WorkflowActivities.CardIssuance ? ActivityResults.Requested
        : ActivityResults.Passed;

    private static int Severity(FindingOutcome outcome) => outcome switch
    {
        FindingOutcome.NotSatisfied => 3,
        FindingOutcome.ReviewRequired => 2,
        FindingOutcome.Unknown => 1,
        _ => 0,
    };
}

/// <summary>Branch and outcome decisions shared by the runtime and the dry run, so both take the same route.</summary>
public static class WorkflowBranching
{
    /// <summary>The next step of a branch with cases or a legacy condition, and why. Legacy conditions need the caller's answer in facts.</summary>
    public static (string? Next, string Why) Choose(WorkflowStep step, IReadOnlyDictionary<string, string?> facts)
    {
        if (step.Cases is { Count: > 0 })
        {
            foreach (var c in step.Cases)
            {
                var result = ConditionEvaluator.Evaluate(c.Condition, facts);
                if (result.Matched)
                {
                    return (c.Next, $"case '{c.Label}': {result.Explanation}");
                }
            }

            return (step.Else, "no case matched");
        }

        var satisfied = step.When switch
        {
            BranchConditions.ActivityPassed => facts.GetValueOrDefault(WorkflowFacts.ActivityPrefix + step.Activity) is ActivityResults.Passed or CheckResultCodes.Clear,
            BranchConditions.FirstVisit => facts.GetValueOrDefault(WorkflowFacts.FirstVisit) == "true",
            _ => facts.GetValueOrDefault(WorkflowFacts.AllSatisfied) == "true",
        };
        return (satisfied ? step.Then : step.Else, step.When == BranchConditions.ActivityPassed ? $"{step.When} {step.Activity}: {satisfied}" : $"{step.When}: {satisfied}");
    }

    /// <summary>The decisions an officer may take at a human task. Without configured outcomes, all of them (the behaviour before ADR-038).</summary>
    public static IReadOnlyList<string> AllowedOutcomes(WorkflowStep step, IReadOnlyDictionary<string, string?> facts) =>
        step.Outcomes is not { Count: > 0 }
            ? HumanOutcomes.All
            : step.Outcomes.Where(o => o.When is null || ConditionEvaluator.Evaluate(o.When, facts).Matched).Select(o => o.Outcome).ToList();
}
