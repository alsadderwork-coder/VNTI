using System.Text.Json;
using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Messaging;

namespace Vnti.UnitTests.Catalogue;

/// <summary>ADR-041: the trip entry, what a trip path may hold, and the consultIssuer activity.</summary>
public sealed class TripPathTests
{
    private static ProductDefinition Seed(string country = "JM")
    {
        using var file = JsonDocument.Parse(File.ReadAllText(TestSeeds.Pack(country)));
        return TestSeeds.Expanded(ProductDefinition.Parse(file.RootElement.GetProperty("definition").GetRawText()), country);
    }

    // The trip steps come from the seeded "trip-recheck" block placed as step "trip".
    private const string Issuer = "trip:issuer";
    private const string Screen = "trip:screen";
    private const string Assess = "trip:assess";

    [Theory]
    [InlineData("JM")]
    [InlineData("TT")]
    [InlineData("BB")]
    [InlineData("GY")]
    [InlineData("BS")]
    [InlineData("HT")]
    [InlineData("SR")]
    [InlineData("BZ")]
    [InlineData("JO")]
    public void Seed_products_have_a_valid_trip_path_that_consults_the_issuer(string country)
    {
        var definition = Seed(country);
        Assert.Empty(definition.Validate());
        Assert.Equal(Issuer, definition.Workflow.TripEntry);
        var path = definition.Workflow.TripPath();
        Assert.Contains(Issuer, path);
        Assert.Equal(WorkflowActivities.ConsultIssuer, definition.Workflow.Get(Issuer).Activity);
        Assert.DoesNotContain(path, id => definition.Workflow.Get(id).Type is StepTypes.HumanTask or StepTypes.AutoGrant);
    }

    [Fact]
    public void Lanes_only_product_has_no_trip_path()
    {
        // ADR-053: the lane enrolment is no longer seeded; it stays a tested example.
        using var file = JsonDocument.Parse(File.ReadAllText(TestSeeds.Examples("BB")!));
        var lanes = file.RootElement.GetProperty("products").EnumerateArray().Single(p => p.GetProperty("productCode").GetString() == "BB-LANES");
        Assert.Null(ProductDefinition.Parse(lanes.GetProperty("definition").GetRawText()).Workflow.TripEntry);
    }

    [Fact]
    public void Trip_steps_are_reachable_only_through_the_trip_entry()
    {
        var jm = Seed();
        var issues = (jm.Workflow with { TripEntry = null }).Issues();
        Assert.Contains(issues, i => i.Code == WorkflowIssueCodes.Unreachable && i.StepId == Issuer);
    }

    [Fact]
    public void Trip_entry_must_name_a_step_other_than_the_first()
    {
        var jm = Seed();
        Assert.Contains(jm.Workflow with { TripEntry = "nowhere" } is var w ? w.Issues() : [], i => i.Code == WorkflowIssueCodes.TripPath);
        Assert.Contains((jm.Workflow with { TripEntry = jm.Workflow.First.Id }).Issues(), i => i.Code == WorkflowIssueCodes.TripPath);
    }

    [Theory]
    [InlineData(StepTypes.Activity, WorkflowActivities.Payment)]
    [InlineData(StepTypes.Activity, WorkflowActivities.CardIssuance)]
    [InlineData(StepTypes.Activity, WorkflowActivities.DestinationIdentity)]
    [InlineData(StepTypes.AutoGrant, null)]
    public void Trip_path_may_not_decide_charge_issue_or_start_an_identity_session(string type, string? activity)
    {
        var jm = Seed();
        var steps = jm.Workflow.Steps.ToList();
        var assess = steps.FindIndex(s => s.Id == Assess);
        steps.Insert(assess, new WorkflowStep("trip-bad", type, Assess, Activity: activity));
        steps[steps.FindIndex(s => s.Id == Screen)] = steps.First(s => s.Id == Screen) with { Next = "trip-bad" };
        var issues = (jm.Workflow with { Steps = steps }).Issues();
        Assert.Contains(issues, i => i.Code == WorkflowIssueCodes.TripPath && i.StepId == "trip-bad");
    }

    [Fact]
    public void Trip_path_may_not_lead_into_the_officer_task()
    {
        var jm = Seed();
        var steps = jm.Workflow.Steps.Select(s => s.Id == Assess ? s with { Next = "review" } : s).ToList();
        Assert.Contains((jm.Workflow with { Steps = steps }).Issues(), i => i.Code == WorkflowIssueCodes.TripPath && i.StepId == "review");
    }

    [Fact]
    public void Consult_issuer_waits_is_system_signalled_and_has_trip_facts()
    {
        Assert.True(WorkflowActivities.Waits(WorkflowActivities.ConsultIssuer));
        Assert.True(SystemEvents.IsReserved(SystemEvents.IssuerAnswered));
        Assert.Contains(WorkflowCatalogue.Activities, a => a.Code == WorkflowActivities.ConsultIssuer && a.Waits && !a.InParallel);
        var facts = WorkflowCatalogue.FactsFor(Seed().Workflow, null);
        Assert.Contains(facts, f => f.Field == WorkflowFacts.TripMode && f.Values!.SequenceEqual(WorkflowFacts.TripModes));
        Assert.Contains(facts, f => f.Field == WorkflowFacts.TripDaysToArrival && f.Type == FactTypes.Number);
        Assert.Equal(FactTypes.Number, WorkflowFacts.TypeOf(WorkflowFacts.TripDaysToArrival, Seed().Workflow, null));
    }

    [Fact]
    public void A_block_keeps_the_trip_entry_when_expanded()
    {
        using var file = JsonDocument.Parse(File.ReadAllText(TestSeeds.Pack("JM")));
        var design = ProductDefinition.Parse(file.RootElement.GetProperty("definition").GetRawText());
        Assert.Equal("trip", design.Workflow.TripEntry);
        var (expanded, problems) = WorkflowBlocks.Expand(design.Workflow, TestSeeds.Blocks("JM"));
        Assert.Empty(problems);
        Assert.Equal(Issuer, expanded.TripEntry);
    }

    [Fact]
    public void Trip_messages_carry_no_booking_reference_or_personal_data()
    {
        var declared = typeof(TripDeclaredV1).GetProperties().Select(p => p.Name).ToList();
        Assert.DoesNotContain("BookingReference", declared);
        var answer = typeof(IssuerConsultationResultV1).GetProperties().Select(p => p.Name).ToList();
        Assert.Equal(["DraftId", "ConsultationId", "Result", "Reasons", "AnsweredAt"], answer);
    }
}
