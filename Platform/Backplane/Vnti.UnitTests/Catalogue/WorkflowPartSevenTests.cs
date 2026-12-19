using Vnti.Core.Services.Catalogue;

namespace Vnti.UnitTests.Catalogue;

/// <summary>Officer portal plan items 27 and 32: dated facts and the automated grant's fallback.</summary>
public sealed class WorkflowPartSevenTests
{
    [Theory]
    [InlineData("2000-06-15", "2026-06-14", 25)]
    [InlineData("2000-06-15", "2026-06-15", 26)]
    [InlineData("2004-02-29", "2026-02-28", 22)]
    [InlineData("2004-02-29", "2026-02-27", 21)]
    public void Age_counts_completed_years(string born, string on, int expected)
        => Assert.Equal(expected, WorkflowFacts.WholeYears(DateOnly.Parse(born), DateOnly.Parse(on)));

    [Theory]
    [InlineData("2026-01-31", "2026-07-30", 5)]
    [InlineData("2026-01-31", "2026-07-31", 6)]
    [InlineData("2026-03-15", "2026-03-14", -1)]
    [InlineData("2026-03-15", "2026-03-15", 0)]
    public void Passport_validity_counts_completed_months(string from, string expires, int expected)
        => Assert.Equal(expected, WorkflowFacts.WholeMonths(DateOnly.Parse(from), DateOnly.Parse(expires)));

    [Fact]
    public void Dated_facts_are_numbers_in_the_catalogue()
    {
        var workflow = new WorkflowDefinition([new("end", StepTypes.End)]);
        Assert.Equal(FactTypes.Number, WorkflowFacts.TypeOf(WorkflowFacts.ApplicantAge, workflow, null));
        Assert.Equal(FactTypes.Number, WorkflowFacts.TypeOf(WorkflowFacts.PassportMonthsValidLeft, workflow, null));
        Assert.Equal(FactTypes.Text, WorkflowFacts.TypeOf(WorkflowFacts.PassportExpiresOn, workflow, null));
        var facts = WorkflowCatalogue.FactsFor(workflow, null);
        Assert.Contains(facts, f => f.Field == WorkflowFacts.ApplicantAge);
        Assert.Contains(facts, f => f.Field == WorkflowFacts.PassportMonthsValidLeft);
        var dated = WorkflowFacts.DatedFacts(new DateOnly(1990, 5, 1), new DateOnly(2027, 1, 1), new DateOnly(2026, 12, 19));
        Assert.Equal("36", dated[WorkflowFacts.ApplicantAge]);
        Assert.Equal("0", dated[WorkflowFacts.PassportMonthsValidLeft]);
    }

    [Fact]
    public void An_automated_grant_names_where_a_refused_grant_goes()
    {
        List<WorkflowStep> steps =
        [
            new("grant", StepTypes.AutoGrant, "end", Else: "review"),
            new("review", StepTypes.HumanTask, "end", Role: "officer"),
            new("end", StepTypes.End),
        ];
        Assert.Empty(new WorkflowDefinition(steps).Validate());

        var toItself = steps.Select(s => s.Id == "grant" ? s with { Else = "grant" } : s).ToList();
        Assert.Contains(new WorkflowDefinition(toItself).Issues(), i => i.Code == WorkflowIssueCodes.AutoGrantFallback);

        var toNext = steps.Select(s => s.Id == "grant" ? s with { Else = "end" } : s).ToList();
        Assert.Contains(new WorkflowDefinition(toNext).Issues(), i => i.Code == WorkflowIssueCodes.AutoGrantFallback);
    }
}

/// <summary>Officer portal plan item 29: a one-off block holds its steps inside the workflow and is copied in like a published one.</summary>
public sealed class InlineBlockTests
{
    [Fact]
    public void A_one_off_block_expands_without_a_published_block()
    {
        List<WorkflowStep> inner =
        [
            new("tell", StepTypes.Notification, "done", Notification: new NotificationStepConfig("Checks started.")),
            new("done", StepTypes.End),
        ];
        List<WorkflowStep> steps =
        [
            new("pre", StepTypes.Block, "review", Inline: inner),
            new("review", StepTypes.HumanTask, "end", Role: "officer"),
            new("end", StepTypes.End),
        ];
        var design = new WorkflowDefinition(steps);
        Assert.DoesNotContain(design.Issues(), i => i.Code == WorkflowIssueCodes.Block);
        var (expanded, problems) = WorkflowBlocks.Expand(design, (_, _) => null);
        Assert.Empty(problems);
        Assert.Equal("pre:tell", expanded.Steps[0].Id);
        Assert.Equal("review", expanded.Get("pre:tell").Next);

        var withOfficer = steps.Select(s => s.Id == "pre" ? s with { Inline = [new("x", StepTypes.HumanTask, "done", Role: "officer"), new("done", StepTypes.End)] } : s).ToList();
        Assert.Contains(new WorkflowDefinition(withOfficer).Issues(), i => i.Code == WorkflowIssueCodes.Block && i.StepId == "pre");
    }
}
