using System.Text.Json;
using Vnti.Core.Services.Assessments;
using Vnti.Core.Services.Catalogue;

namespace Vnti.UnitTests.Catalogue;

/// <summary>ADR-038: typed conditions, officer outcomes, HTTP and notification steps, blocks, dry run and the designer catalogue.</summary>
public sealed class WorkflowAuthoringTests
{
    private static ProductDefinition Seed()
    {
        using var file = JsonDocument.Parse(File.ReadAllText(TestSeeds.Pack("JM")));
        return TestSeeds.Expanded(ProductDefinition.Parse(file.RootElement.GetProperty("definition").GetRawText()), "JM");
    }

    private static readonly WorkflowStep End = new("end", StepTypes.End);

    private static WorkflowStep Review(params HumanOutcome[] outcomes) => new("review", StepTypes.HumanTask, "end", Role: "officer", Outcomes: outcomes.Length == 0 ? null : outcomes);

    private static WorkflowStep Lookup(string id = "lookup", string next = "route") =>
        new(id, StepTypes.Http, next, Http: new HttpStepConfig("registry", "POST", "/v1/lookup", [new HttpField("nationality", WorkflowFacts.Nationality)], [new HttpOutput("band", "/risk/band")]));

    private static Dictionary<string, string?> Facts(params (string Key, string? Value)[] values) => values.ToDictionary(v => v.Key, v => v.Value, StringComparer.Ordinal);

    [Fact]
    public void Conditions_combine_groups_and_explain_the_result()
    {
        var condition = new ConditionGroup(ConditionGroup.Or,
            [new ConditionRule(WorkflowFacts.FirstVisit, ConditionOperators.EqualTo, "true")],
            [new ConditionGroup(ConditionGroup.And, [
                new ConditionRule(WorkflowFacts.Nationality, ConditionOperators.In, Values: ["JAM", "TTO"]),
                new ConditionRule("http.lookup.score", ConditionOperators.GreaterOrEqual, "70")])]);

        Assert.True(ConditionEvaluator.Evaluate(condition, Facts((WorkflowFacts.FirstVisit, "true"))).Matched);
        Assert.True(ConditionEvaluator.Evaluate(condition, Facts((WorkflowFacts.FirstVisit, "false"), (WorkflowFacts.Nationality, "TTO"), ("http.lookup.score", "71"))).Matched);
        var miss = ConditionEvaluator.Evaluate(condition, Facts((WorkflowFacts.FirstVisit, "false"), (WorkflowFacts.Nationality, "TTO"), ("http.lookup.score", "9")));
        Assert.False(miss.Matched);
        Assert.False(string.IsNullOrWhiteSpace(miss.Explanation));

        // A missing fact never satisfies a comparison, only isNull.
        Assert.False(ConditionEvaluator.Matches(new ConditionRule("http.lookup.score", ConditionOperators.LessThan, "50"), null));
        Assert.True(ConditionEvaluator.Matches(new ConditionRule("http.lookup.score", ConditionOperators.IsNull), null));
    }

    [Fact]
    public void Conditions_are_checked_against_the_type_of_each_fact()
    {
        string? Type(string field) => field switch
        {
            WorkflowFacts.FirstVisit => FactTypes.Boolean,
            "http.lookup.score" => FactTypes.Number,
            _ => null,
        };

        Assert.Empty(ConditionEvaluator.Validate(ConditionGroup.Of(new ConditionRule("http.lookup.score", ConditionOperators.GreaterThan, "10")), Type));
        Assert.NotEmpty(ConditionEvaluator.Validate(ConditionGroup.Of(new ConditionRule("nobody.knows", ConditionOperators.EqualTo, "x")), Type));
        Assert.NotEmpty(ConditionEvaluator.Validate(ConditionGroup.Of(new ConditionRule(WorkflowFacts.FirstVisit, ConditionOperators.GreaterThan, "1")), Type));
        Assert.NotEmpty(ConditionEvaluator.Validate(ConditionGroup.Of(new ConditionRule("http.lookup.score", ConditionOperators.GreaterThan, "ten")), Type));

        var deep = new ConditionGroup(Groups: [new(Groups: [new(Groups: [new(Groups: [new(Rules: [new ConditionRule(WorkflowFacts.FirstVisit, ConditionOperators.IsNull)])])])])]);
        Assert.NotEmpty(ConditionEvaluator.Validate(deep, Type));
    }

    [Fact]
    public void Structured_issues_name_the_step_and_find_unreachable_steps_and_unsafe_http()
    {
        var steps = new List<WorkflowStep>
        {
            new("start", StepTypes.Policy, "review"),
            Review(),
            new("orphan", StepTypes.Policy, "end"),
            End,
        };
        Assert.Contains(new WorkflowDefinition(steps).Issues(), i => i.Code == WorkflowIssueCodes.Unreachable && i.StepId == "orphan");
        steps[2] = steps[2] with { Id = "bad id!" };
        Assert.Contains(new WorkflowDefinition(steps).Issues(), i => i.Code == WorkflowIssueCodes.BadId && i.StepId == "bad id!");

        var http = new List<WorkflowStep>
        {
            new("lookup", StepTypes.Http, "review", Http: new HttpStepConfig("registry", "GET", "https://elsewhere.example/x")),
            Review(),
            End,
        };
        Assert.Contains(new WorkflowDefinition(http).Issues(), i => i.Code == WorkflowIssueCodes.Http && i.StepId == "lookup");

        // ADR-071: answers and personal data go only to a connection approved for personal data.
        Assert.True(HttpStepConfig.MaySend(WorkflowFacts.AnswerPrefix + "purpose"));
        Assert.False(HttpStepConfig.MaySendWithoutPersonalData(WorkflowFacts.AnswerPrefix + "purpose"));
        Assert.False(HttpStepConfig.MaySendWithoutPersonalData(HttpFacts.DocumentNumber));
        Assert.True(HttpStepConfig.MaySendWithoutPersonalData(WorkflowFacts.Nationality));
        var cir = new HttpStepConfig("cir", "POST", "/v1/person", [new HttpField("surname", HttpFacts.Surname), new HttpField("nat", WorkflowFacts.Nationality)]);
        Assert.Equal(["surname"], cir.PersonalFields().Select(f => f.Name));
        var withPersonal = new List<WorkflowStep> { new("cir", StepTypes.Http, "review", Http: cir), Review(), End };
        Assert.DoesNotContain(new WorkflowDefinition(withPersonal).Issues(), i => i.Code == WorkflowIssueCodes.Http);
    }

    [Fact]
    public void Grant_or_refuse_must_stay_open_to_the_officer_without_a_condition()
    {
        var onlyIfMatched = new HumanOutcome(HumanOutcomes.Grant, ConditionGroup.Of(new ConditionRule(WorkflowFacts.FirstVisit, ConditionOperators.EqualTo, "false")));
        var steps = new List<WorkflowStep> { Review(onlyIfMatched), End };
        Assert.Contains(new WorkflowDefinition(steps).Issues(), i => i.Code == WorkflowIssueCodes.Outcome);

        var review = Review(new HumanOutcome(HumanOutcomes.Refuse), onlyIfMatched);
        Assert.DoesNotContain(new WorkflowDefinition([review, End]).Issues(), i => i.Code == WorkflowIssueCodes.Outcome);
        Assert.Equal([HumanOutcomes.Refuse], WorkflowBranching.AllowedOutcomes(review, Facts((WorkflowFacts.FirstVisit, "true"))));
        Assert.Equal([HumanOutcomes.Refuse, HumanOutcomes.Grant], WorkflowBranching.AllowedOutcomes(review, Facts((WorkflowFacts.FirstVisit, "false"))));
        Assert.Equal(HumanOutcomes.All, WorkflowBranching.AllowedOutcomes(Review(), Facts()));
    }

    [Fact]
    public void A_block_is_copied_in_with_prefixed_ids_and_hands_back_at_its_end()
    {
        IReadOnlyList<WorkflowStep> inner =
        [
            Lookup(next: "route"),
            new("route", StepTypes.Branch, Else: "done", Cases: [new BranchCase("High", ConditionGroup.Of(new ConditionRule("http.lookup.band", ConditionOperators.EqualTo, "high")), "notify")]),
            new("notify", StepTypes.Notification, "done", Notification: new NotificationStepConfig("Your application needs a closer look.")),
            new("done", StepTypes.End),
        ];
        Assert.Empty(WorkflowBlocks.Validate(inner));
        Assert.NotEmpty(WorkflowBlocks.Validate([Review(), End]));

        var workflow = new WorkflowDefinition([new("checks", StepTypes.Block, "review", Block: "registry-check", BlockVersion: 2), Review(), End]);
        var (expanded, problems) = WorkflowBlocks.Expand(workflow, (code, version) => code == "registry-check" && version == 2 ? inner : null);
        Assert.Empty(problems);
        Assert.Equal("checks:lookup", expanded.First.Id);
        var route = expanded.Steps.Single(s => s.Id == "checks:route");
        Assert.Equal("review", route.Else);
        Assert.Equal("checks:notify", route.Cases![0].Next);
        Assert.Equal("http.checks:lookup.band", route.Cases[0].Condition.Rules![0].Field);
        Assert.Equal("review", expanded.Steps.Single(s => s.Id == "checks:notify").Next);
        Assert.DoesNotContain(expanded.Steps, s => s.Type == StepTypes.Block);
        Assert.Empty(expanded.Validate());

        var (_, missing) = WorkflowBlocks.Expand(workflow, (_, _) => null);
        Assert.Single(missing);
    }

    [Fact]
    public void A_dry_run_follows_the_conditions_and_reports_what_was_not_called()
    {
        var seed = Seed();
        var definition = seed with
        {
            Workflow = new WorkflowDefinition(
            [
                Lookup(),
                new("route", StepTypes.Branch, Else: "review", Cases: [new BranchCase("Lookup failed", ConditionGroup.Of(new ConditionRule("http.lookup.result", ConditionOperators.EqualTo, ActivityResults.Failed)), "tell")]),
                new("tell", StepTypes.Notification, "assess", Notification: new NotificationStepConfig("We are checking your details.")),
                new("assess", StepTypes.Policy, "review"),
                Review(new HumanOutcome(HumanOutcomes.Refuse), new HumanOutcome(HumanOutcomes.RequestInformation)),
                End,
            ]),
        };
        var now = DateTimeOffset.Parse("2026-12-15T12:00:00Z", System.Globalization.CultureInfo.InvariantCulture);
        var synthetic = PolicySimulation.Cases(definition, null, now)[0];

        var failed = WorkflowDryRun.Run(definition, synthetic, new DryRunScript(synthetic.Id, HttpStatus: new Dictionary<string, int> { ["lookup"] = 503 }, HumanOutcome: HumanOutcomes.Refuse), now);
        Assert.Equal(["lookup", "route", "tell", "assess", "review"], failed.Steps.Select(s => s.StepId).Take(5));
        Assert.Contains("not called", failed.Steps[0].Detail, StringComparison.Ordinal);
        Assert.Equal("not sent", failed.Steps.Single(s => s.StepId == "tell").Outcome);
        Assert.Equal(WorkflowDryRun.Refused, failed.Status);

        var passed = WorkflowDryRun.Run(definition, synthetic, new DryRunScript(synthetic.Id, HumanOutcome: HumanOutcomes.Refuse), now);
        Assert.DoesNotContain(passed.Steps, s => s.StepId == "tell");
    }

    [Fact]
    public void A_dry_run_with_a_trip_reopens_the_granted_run_at_the_trip_entry()
    {
        var seed = Seed();
        Assert.NotNull(seed.Workflow.TripEntry);
        var now = DateTimeOffset.Parse("2026-12-15T12:00:00Z", System.Globalization.CultureInfo.InvariantCulture);
        var synthetic = PolicySimulation.Cases(seed, null, now)[0];

        var plain = WorkflowDryRun.Run(seed, synthetic, new DryRunScript(synthetic.Id), now);
        var trip = WorkflowDryRun.Run(seed, synthetic, new DryRunScript(synthetic.Id, TripMode: "sea"), now);

        Assert.Equal(WorkflowDryRun.Completed, trip.Status);
        Assert.DoesNotContain(plain.Steps, s => s.Type == "trip");
        var reopened = trip.Steps.Single(s => s.Type == "trip");
        Assert.Equal(seed.Workflow.TripEntry, reopened.StepId);
        Assert.Equal("sea", trip.Facts[WorkflowFacts.TripMode]);
        Assert.Contains(trip.Steps.SkipWhile(s => s.Type != "trip"), s => s.StepId == seed.Workflow.TripEntry && s.Type != "trip");
    }

    [Fact]
    public void The_designer_catalogue_describes_every_step_type_and_activity_in_both_languages()
    {
        Assert.Equal(StepTypes.All.Order(StringComparer.Ordinal), WorkflowCatalogue.Steps.Select(s => s.Code).Order(StringComparer.Ordinal));
        Assert.Equal(WorkflowActivities.All.Order(StringComparer.Ordinal), WorkflowCatalogue.Activities.Select(a => a.Code).Order(StringComparer.Ordinal));
        Assert.All(WorkflowCatalogue.Steps, s => Assert.False(string.IsNullOrWhiteSpace(s.Name.Ar)));

        var seed = Seed();
        var facts = WorkflowCatalogue.FactsFor(seed.Workflow, seed.Questions);
        Assert.Contains(facts, f => f.Field == WorkflowFacts.FirstVisit && f.Type == FactTypes.Boolean);
        Assert.All(facts, f => Assert.NotNull(WorkflowFacts.TypeOf(f.Field, seed.Workflow, seed.Questions)));
    }
}
