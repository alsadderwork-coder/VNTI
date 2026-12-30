using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Catalogue;

namespace Vnti.UnitTests.Catalogue;

/// <summary>ADR-093: the trip workflow chosen in Country settings.</summary>
public sealed class TripWorkflowsTests
{
    private static readonly WorkflowStep[] Steps =
    [
        new("ask", StepTypes.Activity, Next: "assess") { Activity = WorkflowActivities.ConsultIssuer },
        new("assess", StepTypes.Policy, Next: "done"),
        new("done", StepTypes.End),
    ];

    [Fact]
    public void A_block_becomes_a_workflow_that_starts_at_its_first_step_and_ends()
    {
        Assert.Empty(TripWorkflows.Problems(Steps));
        var workflow = TripWorkflows.Of("TRIP", 2, "Trip clearance", Steps);
        Assert.StartsWith(TripWorkflows.StepPrefix, workflow.First.Id, StringComparison.Ordinal);
        Assert.Equal(WorkflowActivities.ConsultIssuer, workflow.First.Activity);
        Assert.Contains(workflow.Steps, s => s.Type == StepTypes.End);
    }

    [Fact]
    public void A_trip_never_takes_a_payment()
    {
        WorkflowStep[] steps = [new("pay", StepTypes.Activity) { Activity = WorkflowActivities.Payment }];
        Assert.Contains(TripWorkflows.Problems(steps), p => p.Contains("'pay'", StringComparison.Ordinal));
    }
}
