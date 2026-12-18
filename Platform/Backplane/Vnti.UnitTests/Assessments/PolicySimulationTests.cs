using System.Text.Json;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Assessments;
using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Messaging;

namespace Vnti.UnitTests.Assessments;

public sealed class PolicySimulationTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);

    private static ProductDefinition Seed(string country)
    {
        using var file = JsonDocument.Parse(File.ReadAllText(TestSeeds.Pack(country)));
        return ProductDefinition.Parse(file.RootElement.GetProperty("definition").GetRawText());
    }

    /// <summary>
    /// ADR-063: the seeded pre-clearances ask no trip questions any more; a product that still asks the stay (a visa from
    /// the examples, for instance) keeps the answer-based rules the simulation exercises.
    /// </summary>
    private static ProductDefinition WithStayQuestions(ProductDefinition definition) => definition with
    {
        Questions = [.. definition.Questions, new QuestionDefinition("arrivalDate", "Intended arrival date", QuestionDefinition.Date, true), new QuestionDefinition("stayDays", "Length of stay (days)", QuestionDefinition.Number, true)],
        Rules = [.. definition.Rules, new RuleDefinition("stay-length", AssessmentDimension.ImmigrationTravel, RuleKinds.MaxStay, Answer: "stayDays"), new RuleDefinition("doc-validity", AssessmentDimension.ImmigrationTravel, RuleKinds.DocumentValidity, Answer: "arrivalDate", MinMonths: 6)],
    };

    [Theory]
    [InlineData("TT")]
    [InlineData("JM")]
    public void Baseline_meets_every_rule_and_each_variation_goes_to_an_officer(string country)
    {
        var definition = Seed(country);
        var results = PolicySimulation.Run(definition, null, Now);

        var baseline = results.Single(r => r.CaseId == "baseline");
        Assert.All(baseline.Findings, f => Assert.Equal(FindingOutcome.Satisfied, f.Outcome));
        Assert.True(results.Count > 3);
        Assert.All(results.Where(r => r.CaseId != "baseline"), r =>
        {
            Assert.Equal(SimulationRoutes.OfficerReview, r.Route);
            Assert.Contains(r.Findings, f => f.Outcome != FindingOutcome.Satisfied);
        });
        Assert.All(results, r => Assert.Contains(r.Route, new[] { SimulationRoutes.AutoGrantEligible, SimulationRoutes.OfficerReview }));
    }

    [Fact]
    public void Shorter_maximum_stay_shows_which_cases_change_against_the_published_version()
    {
        var published = WithStayQuestions(Seed("TT"));
        Assert.Empty(published.Validate());
        var draft = published with { MaxStayDays = 5 };
        var results = PolicySimulation.Run(draft, published, Now);

        Assert.Contains(results, r => r.Changed);
        var changed = results.Where(r => r.Changed).ToList();
        Assert.All(changed, r => Assert.NotNull(r.CurrentFindings));
        Assert.Contains(changed, r => r.CaseId == "baseline" || r.CaseId == "stay-over-maximum");
        Assert.DoesNotContain(results, r => r.CaseId.StartsWith("check-", StringComparison.Ordinal) && r.Changed);
    }

    [Fact]
    public void Identical_versions_change_nothing()
    {
        var published = Seed("TT");
        Assert.DoesNotContain(PolicySimulation.Run(published, published, Now), r => r.Changed);
    }
}
