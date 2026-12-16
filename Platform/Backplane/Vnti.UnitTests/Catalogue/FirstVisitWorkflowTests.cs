using System.Text.Json;
using Vnti.Core.Services.Catalogue;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Assessments;
using Vnti.Infra.Services.Catalogue;
using Vnti.Infra.Services.Exchange;
using Vnti.Infra.Services.Integrations;
using Vnti.Infra.Services.Movement;
using Vnti.Infra.Services.Notifications;
using Vnti.Infra.Services.Payments;
using Vnti.Infra.Services.Reporting;
using Vnti.Infra.Services.Scheduling;
using Vnti.Infra.Services.Trips;
using Vnti.Infra.Services.Wallet;
using Vnti.Infra.Settings;

namespace Vnti.UnitTests.Catalogue;

/// <summary>ADR-034: the destination identity activity and the firstVisit branch condition.</summary>
public sealed class FirstVisitWorkflowTests
{
    private static readonly WorkflowStep End = new("end", StepTypes.End);

    [Fact]
    public void A_country_places_the_destination_identity_step_behind_a_first_visit_branch()
    {
        List<WorkflowStep> steps =
        [
            new("first", StepTypes.Branch, When: BranchConditions.FirstVisit, Then: "verify", Else: "assess"),
            new("verify", StepTypes.Activity, "assess", Activity: WorkflowActivities.DestinationIdentity),
            new("assess", StepTypes.Policy, "review"),
            new("review", StepTypes.HumanTask, "end", Role: "officer"),
            End,
        ];
        Assert.Empty(new WorkflowDefinition(steps).Validate());
    }

    [Fact]
    public void The_destination_identity_step_waits_so_it_cannot_run_in_a_parallel_branch()
    {
        List<WorkflowStep> steps =
        [
            new("checks", StepTypes.Parallel, Branches: ["verify", "screen"], Join: "assess"),
            new("verify", StepTypes.Activity, "assess", Activity: WorkflowActivities.DestinationIdentity),
            new("screen", StepTypes.Activity, "assess", Activity: WorkflowActivities.Screening),
            new("assess", StepTypes.Policy, "review"),
            new("review", StepTypes.HumanTask, "end", Role: "officer"),
            End,
        ];
        Assert.Contains(new WorkflowDefinition(steps).Validate(), p => p.Contains("destination identity", StringComparison.Ordinal));
        Assert.True(SystemEvents.IsReserved(SystemEvents.IdentityVerified));
    }

    [Fact]
    public void The_seed_product_of_Jamaica_verifies_first_time_visitors_itself()
    {
        using var file = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "SeedData", "JM.json")));
        var definition = ProductDefinition.Parse(file.RootElement.GetProperty("definition").GetRawText());
        Assert.Empty(definition.Validate());
        Assert.Equal(BranchConditions.FirstVisit, definition.Workflow.First.When);
    }

    [Theory]
    [InlineData("passed,passed,passed", "passed")]
    [InlineData("passed,failed,notchecked", "failed")]
    [InlineData("passed,passed,inconclusive", "review")]
    public void Provider_outcomes_become_one_activity_result(string outcomes, string expected)
    {
        var kinds = new[] { "ChipPassiveAuthentication", "Liveness", "FaceMatch" };
        var checks = outcomes.Split(',').Select((o, i) => new IdentityCheckOutcome(kinds[i], o)).ToList();
        Assert.Equal(expected, SvcDestinationIdentity.Evaluate(checks).Outcome);
    }

    [Fact]
    public void Without_a_face_match_the_result_goes_to_an_officer()
    {
        Assert.Equal(ActivityResults.Review, SvcDestinationIdentity.Evaluate([new("Liveness", "passed")]).Outcome);
        Assert.Equal(ActivityResults.Review, SvcDestinationIdentity.Evaluate([]).Outcome);
    }
}
