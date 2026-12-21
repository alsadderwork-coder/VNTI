using Vnti.Core.Services.Catalogue;

namespace Vnti.UnitTests.Catalogue;

/// <summary>Officer portal plan item 28: the activity catalogue's rules and how a catalogue activity becomes a step.</summary>
public sealed class ActivityCatalogueTests
{
    private static ActivityDefinitionBody Document() => new(
        ActivityCatalogue.Document, new("Extra documents", "وثائق إضافية"), null, "file", "#84cc16", [ActivityCatalogue.Application], false,
        Request: new InformationStepConfig("Please add:", 7, [new RequestedDocument("Bank letter"), new RequestedDocument("Hotel booking", false)]));

    [Fact]
    public void Built_in_activities_are_operational_entries_and_codes_are_told_apart()
    {
        var builtIns = ActivityCatalogue.BuiltIns();
        Assert.All(builtIns, b => Assert.Equal(ActivityCatalogue.Operational, b.Category));
        Assert.Equal(WorkflowActivities.All.Count, builtIns.Count);
        Assert.True(ActivityCatalogue.IsCatalogueCode("BANK_LETTER"));
        Assert.False(ActivityCatalogue.IsCatalogueCode("screening"));
        Assert.DoesNotContain(builtIns, b => ActivityCatalogue.IsCatalogueCode(b.Code));
    }

    private static ActivityDefinitionBody Http(string method, IReadOnlyList<HttpField> body, IReadOnlyList<HttpOutput>? outputs = null) => new(
        ActivityCatalogue.Http, new("Register check", "فحص السجل"), null, null, null, [ActivityCatalogue.Application], false,
        Http: new HttpStepConfig("national-register", method, "/history", body, outputs));

    [Fact]
    public void An_http_activity_sends_known_facts_reads_named_values_and_a_get_sends_nothing()
    {
        Assert.Empty(ActivityCatalogue.Validate("REGISTER_CHECK", Http("POST", [new("number", "application.number"), new("surname", "person.surname")], [new("decision", "/result/decision")])));
        Assert.Contains(ActivityCatalogue.Validate("REGISTER_CHECK", Http("GET", [new("number", "application.number")])), p => p.Contains("GET sends no fields", StringComparison.Ordinal));
        Assert.Empty(ActivityCatalogue.Validate("REGISTER_CHECK", Http("GET", [], [new("decision", "/result/decision")])));
        Assert.Contains(ActivityCatalogue.Validate("REGISTER_CHECK", Http("POST", [new("number", "application.number"), new("number", "applicant.nationality")])), p => p.Contains("own name", StringComparison.Ordinal));
        Assert.NotEmpty(ActivityCatalogue.Validate("REGISTER_CHECK", Http("POST", [new("x", "not.a.fact")])));
        Assert.NotEmpty(ActivityCatalogue.Validate("REGISTER_CHECK", Http("POST", [], [new("status", "/status")])));
        Assert.NotEmpty(ActivityCatalogue.Validate("REGISTER_CHECK", Http("POST", Enumerable.Range(0, HttpStepConfig.MaxFields + 1).Select(i => new HttpField($"f{i}", "application.number")).ToList())));
    }

    private static ActivityDefinitionBody Information(string? form = "TRAVEL-HISTORY") => new(
        ActivityCatalogue.AdditionalInformation, new("Travel history", "سجل السفر"), null, null, null, [ActivityCatalogue.Application], false,
        Request: new InformationStepConfig("Tell us about your recent travel.", 7, FormCode: form));

    [Fact]
    public void A_country_cannot_add_an_operational_or_a_document_activity()
    {
        // ADR-071: documents are asked for by the officer from a claimed case.
        Assert.Contains(ActivityCatalogue.Validate("EXTRA_DOCS", Document()), p => p.Contains("officer", StringComparison.Ordinal));
        Assert.Contains(ActivityCatalogue.Validate("EXTRA_DOCS", Document() with { Category = ActivityCatalogue.Operational }), p => p.Contains("built in", StringComparison.Ordinal));
        Assert.NotEmpty(ActivityCatalogue.Validate("extra", Information()));
        Assert.NotEmpty(ActivityCatalogue.Validate("EXTRA_DOCS", Document() with { Http = null, Category = ActivityCatalogue.Http }));
    }

    [Fact]
    public void Additional_information_asks_a_form_of_the_library()
    {
        Assert.Empty(ActivityCatalogue.Validate("TRAVEL_HISTORY", Information()));
        Assert.Contains(ActivityCatalogue.Validate("TRAVEL_HISTORY", Information(form: null)), p => p.Contains("Workflow > Forms", StringComparison.Ordinal));
        Assert.NotEmpty(ActivityCatalogue.Validate("TRAVEL_HISTORY", Information() with { Request = new InformationStepConfig("q", 7, [new RequestedDocument("Bank letter")], "TRAVEL-HISTORY") }));
    }

    [Fact]
    public void Applies_to_is_enforced_on_the_application_and_trip_paths()
    {
        var design = new WorkflowDefinition(
        [
            new("ask", StepTypes.Activity, "review", Activity: "TRAVEL_HISTORY"),
            new("review", StepTypes.HumanTask, "end", Role: "officer"),
            new("trip-ask", StepTypes.Activity, "end", Activity: "TRAVEL_HISTORY"),
            new("end", StepTypes.End),
        ], TripEntry: "trip-ask");
        var applicationOnly = Information();
        var (_, problems) = ActivityCatalogue.Expand(design, (_, _) => applicationOnly);
        Assert.Contains(problems, p => p.Contains("'trip-ask'", StringComparison.Ordinal) && p.Contains("trip path", StringComparison.Ordinal));
        Assert.DoesNotContain(problems, p => p.Contains("'ask'", StringComparison.Ordinal));

        var tripOnly = Information() with { AppliesTo = [ActivityCatalogue.Trip] };
        var (_, tripProblems) = ActivityCatalogue.Expand(design, (_, _) => tripOnly);
        Assert.Contains(tripProblems, p => p.Contains("'ask'", StringComparison.Ordinal) && p.Contains("application path", StringComparison.Ordinal));

        var both = Information() with { AppliesTo = [ActivityCatalogue.Application, ActivityCatalogue.Trip] };
        Assert.Empty(ActivityCatalogue.Expand(design, (_, _) => both).Problems);
    }

    [Fact]
    public void Each_information_step_has_its_own_result_fact()
    {
        var design = new WorkflowDefinition(
        [
            new("first", StepTypes.Activity, "second", Activity: "TRAVEL_HISTORY"),
            new("second", StepTypes.Activity, "route", Activity: WorkflowActivities.RequestInformation, Request: new InformationStepConfig("More?", 7)),
            new("route", StepTypes.Branch, Cases: [new BranchCase("Answered first", ConditionGroup.Of(new ConditionRule("info.first.result", ConditionOperators.EqualTo, ActivityResults.Passed)), "review")], Else: "review"),
            new("review", StepTypes.HumanTask, "end", Role: "officer"),
            new("end", StepTypes.End),
        ]);
        Assert.Equal(FactTypes.Choice, WorkflowFacts.TypeOf("info.first.result", design, null));
        Assert.Equal(FactTypes.Choice, WorkflowFacts.TypeOf("info.second.result", design, null));
        Assert.Null(WorkflowFacts.TypeOf("info.review.result", design, null));
        var facts = WorkflowCatalogue.FactsFor(design, null, code => code == "TRAVEL_HISTORY" ? ActivityCatalogue.AdditionalInformation : null).Select(f => f.Field).ToList();
        Assert.Contains("info.first.result", facts);
        Assert.Contains("info.second.result", facts);
    }

    [Fact]
    public void A_catalogue_activity_is_copied_in_as_a_concrete_step()
    {
        List<WorkflowStep> steps =
        [
            new("docs", StepTypes.Activity, "review", Activity: "EXTRA_DOCS"),
            new("review", StepTypes.HumanTask, "end", Role: "officer"),
            new("end", StepTypes.End),
        ];
        var design = new WorkflowDefinition(steps);
        Assert.DoesNotContain(design.Issues(), i => i.Code == WorkflowIssueCodes.UnknownActivity);

        var (expanded, problems) = ActivityCatalogue.Expand(design, (code, _) => code == "EXTRA_DOCS" ? Document() : null);
        Assert.Empty(problems);
        var docs = expanded.Get("docs");
        Assert.Equal(WorkflowActivities.RequestInformation, docs.Activity);
        Assert.Equal("review", docs.Next);
        Assert.Equal("Please add: Bank letter; Hotel booking (optional).", docs.Request!.Text());
        Assert.Empty(expanded.Validate());

        var (_, missing) = ActivityCatalogue.Expand(design, (_, _) => null);
        Assert.Single(missing);
    }

    [Fact]
    public void A_notification_names_its_recipients_and_the_officer_role()
    {
        Assert.Empty(new NotificationStepConfig("Your case moved.").Problems());
        Assert.True(new NotificationStepConfig("x").ToTraveller);
        Assert.NotEmpty(new NotificationStepConfig("Case {applicationNumber} needs you.", NotificationStepConfig.Officers).Problems());
        var both = new NotificationStepConfig("Case {applicationNumber} needs you.", NotificationStepConfig.Both, "supervisor");
        Assert.Empty(both.Problems());
        Assert.True(both.ToTraveller && both.ToOfficers);
        Assert.NotEmpty(new NotificationStepConfig("x", "everyone", "officer").Problems());
    }
}
