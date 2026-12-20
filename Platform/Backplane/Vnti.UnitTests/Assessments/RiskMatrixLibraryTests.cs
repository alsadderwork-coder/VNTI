using Vnti.Core.Services.Assessments;
using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Messaging;

namespace Vnti.UnitTests.Assessments;

/// <summary>ADR-069: named risk matrices, chosen by the risk assessment step and pinned when a service version is submitted.</summary>
public sealed class RiskMatrixLibraryTests
{
    private static readonly RiskMatrixSettings Strict = new([new RiskCriterion("first", "First visit", "likelihood", 4, new ConditionGroup(Rules: [new ConditionRule(WorkflowFacts.FirstVisit, ConditionOperators.EqualTo, "true")]))]);

    private static WorkflowDefinition Workflow(params WorkflowStep[] steps) => new([.. steps, new WorkflowStep("end", StepTypes.End)]);

    [Fact]
    public void Submission_pins_the_latest_published_version_and_copies_the_matrix_in()
    {
        var workflow = Workflow(new WorkflowStep("risk", StepTypes.Activity, "end", Activity: WorkflowActivities.RiskAssessment, RiskMatrix: "NON-MEMBER"));
        var (expanded, problems) = RiskMatrices.Expand(workflow, (code, version) => code == "NON-MEMBER" && version is null ? (3, Strict) : null);
        Assert.Empty(problems);
        var step = expanded.Steps[0];
        Assert.Equal(3, step.RiskMatrixVersion);
        Assert.Same(Strict, step.RiskSnapshot);
    }

    [Fact]
    public void A_matrix_that_is_not_published_stops_the_submission()
    {
        var workflow = Workflow(new WorkflowStep("risk", StepTypes.Activity, "end", Activity: WorkflowActivities.RiskAssessment, RiskMatrix: "CARICOM", RiskMatrixVersion: 2));
        var (_, problems) = RiskMatrices.Expand(workflow, (_, _) => null);
        Assert.Contains("risk matrix 'CARICOM' version 2 is not published", Assert.Single(problems), StringComparison.Ordinal);
    }

    [Fact]
    public void Only_a_risk_assessment_step_names_a_matrix_and_the_code_is_checked()
    {
        var wrong = Workflow(new WorkflowStep("screen", StepTypes.Activity, "end", Activity: WorkflowActivities.Screening, RiskMatrix: "STANDARD"));
        Assert.Contains(wrong.Validate(), m => m.Contains("only a risk assessment step", StringComparison.Ordinal));
        var badCode = Workflow(new WorkflowStep("risk", StepTypes.Activity, "end", Activity: WorkflowActivities.RiskAssessment, RiskMatrix: "default"));
        Assert.Contains(badCode.Validate(), m => m.Contains("risk matrix code", StringComparison.Ordinal));
        Assert.False(RiskMatrices.IsCode(RiskMatrices.Default));
    }

    [Fact]
    public void A_library_matrix_needs_a_name_and_a_criterion()
    {
        Assert.Contains(RiskMatrices.Problems("EMPTY", new RiskMatrixBody(new LocalText { ["en"] = "Empty" }, null, RiskMatrixSettings.Empty)), p => p.Contains("at least one criterion", StringComparison.Ordinal));
        Assert.Contains(RiskMatrices.Problems("NONAME", new RiskMatrixBody([], null, Strict)), p => p.StartsWith("name", StringComparison.Ordinal));
        Assert.Empty(RiskMatrices.Problems("NON-MEMBER", new RiskMatrixBody(new LocalText { ["en"] = "Non-member nationals" }, null, Strict)));
        Assert.Equal("NON-MEMBER v3", RiskMatrices.Label("NON-MEMBER", 3));
        Assert.Equal(RiskMatrices.Default, RiskMatrices.Label(null, null));
    }
}
