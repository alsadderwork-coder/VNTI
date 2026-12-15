using System.Text.Json;
using Vnti.Core.Domain.Assessments;
using Vnti.Core.Services.Assessments;
using Vnti.Core.Services.Catalogue;

namespace Vnti.UnitTests.Catalogue;

/// <summary>ADR-007: business activities, parallel branches, timers and wait-for-event, and the fee due stage (FR-PAY-012).</summary>
public sealed class WorkflowDefinitionTests
{
    private static ProductDefinition Seed()
    {
        using var file = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "SeedData", "JM.json")));
        return ProductDefinition.Parse(file.RootElement.GetProperty("definition").GetRawText());
    }

    private static WorkflowStep Step(string id, string type, string? next = null) => new(id, type, next);

    private static readonly WorkflowStep Review = new("review", StepTypes.HumanTask, "end", Role: "officer");
    private static readonly WorkflowStep End = Step("end", StepTypes.End);

    private static List<WorkflowStep> ParallelFlow() =>
    [
        new("checks", StepTypes.Parallel, Branches: ["chip", "screen"], Join: "assess"),
        new("chip", StepTypes.Activity, "identity", Activity: WorkflowActivities.ChipVerification),
        new("identity", StepTypes.Activity, "assess", Activity: WorkflowActivities.IdentityEvidence),
        new("screen", StepTypes.Activity, "cooling", Activity: WorkflowActivities.Screening),
        new("cooling", StepTypes.Timer, "liaison", Minutes: 60),
        new("liaison", StepTypes.WaitForEvent, "assess", Event: "liaisonCleared", TimeoutMinutes: 1440, OnTimeout: "assess"),
        Step("assess", StepTypes.Policy, "route"),
        new("route", StepTypes.Branch, When: BranchConditions.ActivityPassed, Then: "review", Else: "review", Activity: WorkflowActivities.ChipVerification),
        Review,
        End,
    ];

    private static IReadOnlyList<string> Problems(List<WorkflowStep> steps) => new WorkflowDefinition(steps).Validate();

    [Fact]
    public void A_parallel_flow_with_activities_timers_and_waits_is_valid()
    {
        Assert.Empty(Problems(ParallelFlow()));
        var branches = new WorkflowDefinition(ParallelFlow()).BranchSteps();
        Assert.Equal(["chip", "identity"], branches["chip"].Order(StringComparer.Ordinal));
        Assert.Equal(["cooling", "liaison", "screen"], branches["screen"].Order(StringComparer.Ordinal));
    }

    [Fact]
    public void A_branch_may_hold_only_activities_and_waits_and_must_reach_the_join()
    {
        var steps = ParallelFlow();
        steps[2] = steps[2] with { Next = "review" };
        Assert.Contains(Problems(steps), p => p.Contains("only activities", StringComparison.Ordinal));

        steps = ParallelFlow();
        steps[2] = new("identity", StepTypes.Activity, "assess", Activity: WorkflowActivities.Payment);
        Assert.Contains(Problems(steps), p => p.Contains("not payment", StringComparison.Ordinal));
    }

    [Fact]
    public void Nothing_outside_a_branch_may_link_into_it()
    {
        var steps = ParallelFlow();
        steps[6] = steps[6] with { Next = "identity" };
        Assert.Contains(Problems(steps), p => p.Contains("links into a parallel branch", StringComparison.Ordinal));
    }

    [Fact]
    public void Parallel_needs_two_distinct_branches()
    {
        var steps = ParallelFlow();
        steps[0] = steps[0] with { Branches = ["chip"] };
        Assert.Contains(Problems(steps), p => p.Contains("at least two", StringComparison.Ordinal));
    }

    [Fact]
    public void Timers_and_waits_are_bounded_and_system_events_are_reserved()
    {
        var steps = ParallelFlow();
        steps[4] = steps[4] with { Minutes = 0 };
        Assert.Contains(Problems(steps), p => p.Contains("minutes", StringComparison.Ordinal));

        steps = ParallelFlow();
        steps[5] = steps[5] with { Event = SystemEvents.PaymentConfirmed };
        Assert.Contains(Problems(steps), p => p.Contains("system event", StringComparison.Ordinal));

        steps = ParallelFlow();
        steps[5] = steps[5] with { Event = "not a name" };
        Assert.Contains(Problems(steps), p => p.Contains("letters and digits", StringComparison.Ordinal));

        steps = ParallelFlow();
        steps[5] = steps[5] with { TimeoutMinutes = null };
        Assert.Contains(Problems(steps), p => p.Contains("onTimeout needs timeoutMinutes", StringComparison.Ordinal));
    }

    [Fact]
    public void Activities_and_conditions_are_a_closed_vocabulary()
    {
        var steps = ParallelFlow();
        steps[1] = steps[1] with { Activity = "runScript" };
        Assert.Contains(Problems(steps), p => p.Contains("unknown activity", StringComparison.Ordinal));

        steps = ParallelFlow();
        steps[7] = steps[7] with { Activity = null };
        Assert.Contains(Problems(steps), p => p.Contains("activityPassed needs an activity", StringComparison.Ordinal));
    }

    [Fact]
    public void Fee_due_in_the_workflow_needs_exactly_one_payment_activity()
    {
        var jm = Seed();
        Assert.Contains((jm with { FeeDue = FeeDueStages.Workflow }).Validate(), p => p.Contains("exactly one payment", StringComparison.Ordinal));

        var withPayment = jm.Workflow.Steps.ToList();
        withPayment.Insert(0, new("pay", StepTypes.Activity, withPayment[0].Id, Activity: WorkflowActivities.Payment));
        var paid = jm with { Workflow = jm.Workflow with { Steps = withPayment } };
        Assert.Contains(paid.Validate(), p => p.Contains("needs feeDue workflow", StringComparison.Ordinal));
        Assert.Empty((paid with { FeeDue = FeeDueStages.Workflow }).Validate());
        Assert.Contains((jm with { FeeDue = "later" }).Validate(), p => p.Contains("feeDue must be", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("passed", FindingOutcome.Satisfied)]
    [InlineData("review", FindingOutcome.ReviewRequired)]
    [InlineData("failed", FindingOutcome.NotSatisfied)]
    public void ActivityPassed_rule_reads_the_latest_activity_result(string result, FindingOutcome expected)
    {
        var rule = new RuleDefinition("chip", AssessmentDimension.Identity, RuleKinds.ActivityPassed, Check: WorkflowActivities.ChipVerification);
        Assert.Empty(rule.Validate(new HashSet<string>()));
        var finding = PolicyEvaluator.Evaluate([rule], Input([new CheckResult(WorkflowActivities.ChipVerification, CheckStatus.Completed, result, null)]));
        Assert.Equal(expected, Assert.Single(finding).Outcome);

        var unavailable = PolicyEvaluator.Evaluate([rule], Input([new CheckResult(WorkflowActivities.ChipVerification, CheckStatus.Unavailable, ActivityResults.Passed, null)]));
        Assert.Equal(FindingOutcome.Unknown, Assert.Single(unavailable).Outcome);
        Assert.NotEmpty((rule with { Check = "unknown" }).Validate(new HashSet<string>()));
    }

    private static AssessmentInput Input(IReadOnlyList<CheckResult> checks)
    {
        var package = Assessments.PolicyEvaluatorTests.Package();
        return new AssessmentInput(package, checks, 90, DateTimeOffset.UtcNow, null);
    }
}
