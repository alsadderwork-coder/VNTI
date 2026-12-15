using System.Text.Json;
using Vnti.Core.Services.Catalogue;

namespace Vnti.UnitTests.Catalogue;

/// <summary>ADR-035: the card issuance activity runs after the decision, in every seed product that takes applications.</summary>
public sealed class CardIssuanceWorkflowTests
{
    [Fact]
    public void A_card_step_after_the_human_task_and_the_automated_grant_is_a_valid_workflow()
    {
        List<WorkflowStep> steps =
        [
            new("assess", StepTypes.Policy, "route"),
            new("route", StepTypes.Branch, When: BranchConditions.AllSatisfied, Then: "grant", Else: "review"),
            new("grant", StepTypes.AutoGrant, "card"),
            new("review", StepTypes.HumanTask, "card", Role: "officer"),
            new("card", StepTypes.Activity, "end", Activity: WorkflowActivities.CardIssuance),
            new("end", StepTypes.End),
        ];
        Assert.Empty(new WorkflowDefinition(steps).Validate());
        Assert.Contains(WorkflowActivities.CardIssuance, WorkflowActivities.All);
    }

    [Theory]
    [InlineData("JM")]
    [InlineData("TT")]
    [InlineData("GY")]
    [InlineData("BS")]
    [InlineData("HT")]
    [InlineData("SR")]
    [InlineData("BZ")]
    public void Seed_products_issue_the_card_after_every_decision(string country)
    {
        using var file = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "SeedData", $"{country}.json")));
        var definition = ProductDefinition.Parse(file.RootElement.GetProperty("definition").GetRawText());
        Assert.Empty(definition.Validate());
        var card = Assert.Single(definition.Workflow.Steps, s => s.Activity == WorkflowActivities.CardIssuance);
        Assert.Equal(StepTypes.End, definition.Workflow.Get(card.Next!).Type);
        Assert.All(definition.Workflow.Steps.Where(s => s.Type is StepTypes.HumanTask or StepTypes.AutoGrant), s => Assert.Equal(card.Id, s.Next));
    }
}
