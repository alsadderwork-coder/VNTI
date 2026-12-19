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

    [Fact]
    public void A_country_cannot_add_an_operational_activity_and_a_document_activity_names_documents()
    {
        Assert.Empty(ActivityCatalogue.Validate("EXTRA_DOCS", Document()));
        Assert.Contains(ActivityCatalogue.Validate("EXTRA_DOCS", Document() with { Category = ActivityCatalogue.Operational }), p => p.Contains("built in", StringComparison.Ordinal));
        Assert.NotEmpty(ActivityCatalogue.Validate("EXTRA_DOCS", Document() with { Request = new InformationStepConfig("Please add:", 7) }));
        Assert.NotEmpty(ActivityCatalogue.Validate("extra", Document()));
        Assert.NotEmpty(ActivityCatalogue.Validate("EXTRA_DOCS", Document() with { Http = null, Category = ActivityCatalogue.Http }));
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
}
