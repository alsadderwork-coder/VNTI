using Vnti.Core.Services.Messaging;
using Vnti.Infra.Services.Settings;
using Xunit;

namespace Vnti.UnitTests.Settings;

/// <summary>ADR-063 (walkthrough item 13): the country's decision reason list.</summary>
public sealed class DecisionReasonTests
{
    [Fact]
    public void Defaults_hold_both_outcomes_and_pass_validation()
    {
        Assert.Empty(DecisionReason.Validate(DecisionReason.Defaults));
        Assert.Contains(DecisionReason.Defaults, r => r.Outcome == DecisionReason.Grant);
        Assert.Contains(DecisionReason.Defaults, r => r.Outcome == DecisionReason.Refuse);
        Assert.Same(DecisionReason.Defaults, new CaseHandlingSettings().Reasons);
    }

    [Fact]
    public void A_list_without_a_refusal_reason_or_with_bad_codes_is_refused()
    {
        var problems = DecisionReason.Validate(
        [
            new DecisionReason("criteria-met", DecisionReason.Grant, LocalText.Of(("en", "Met"))),
            new DecisionReason("criteria-met", DecisionReason.Grant, LocalText.Of(("en", "Met again"))),
            new DecisionReason("Bad Code", "maybe", LocalText.Of(("ar", "بلا إنجليزية"))),
        ]).ToList();
        Assert.Contains(problems, p => p.Contains("unique", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("for refuse", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("'Bad Code': code", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("'Bad Code': outcome", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("'Bad Code': an English label", StringComparison.Ordinal));
    }

    [Fact]
    public void Settings_views_always_carry_the_list_in_force()
    {
        var body = SvcCountrySettings.WithDefaults(CountrySettingsBody.Defaults);
        Assert.Equal(DecisionReason.Defaults.Count, body.CaseHandling!.DecisionReasons!.Count);
    }
}

/// <summary>ADR-063 (walkthrough item 5): this country's own history as condition facts.</summary>
public sealed class OwnHistoryFactTests
{
    [Fact]
    public void History_facts_are_offered_to_conditions_and_counted_from_decisions()
    {
        var offered = Vnti.Core.Services.Catalogue.WorkflowCatalogue.FactsFor(null, null).Select(f => f.Field).ToList();
        Assert.Contains(Vnti.Core.Services.Catalogue.WorkflowFacts.PreviouslyRefused, offered);
        Assert.Contains(Vnti.Core.Services.Catalogue.WorkflowFacts.PreviousRefusals, offered);

        var now = DateTimeOffset.UnixEpoch;
        var facts = Vnti.Infra.Services.Applications.SvcOwnHistory.Facts(
        [
            new("JMA-1", "JM-PRECLEARANCE", Vnti.Core.Domain.Enums.DecisionOutcome.Refuse, Vnti.Core.Domain.Enums.DecisionStage.Initial, now, "document", false),
            new("JMA-2", "JM-PRECLEARANCE", Vnti.Core.Domain.Enums.DecisionOutcome.Refuse, Vnti.Core.Domain.Enums.DecisionStage.Initial, now, "identity", false),
        ]).ToDictionary();
        Assert.Equal("true", facts[Vnti.Core.Services.Catalogue.WorkflowFacts.PreviouslyRefused]);
        Assert.Equal("false", facts[Vnti.Core.Services.Catalogue.WorkflowFacts.PreviouslyGranted]);
        Assert.Equal("2", facts[Vnti.Core.Services.Catalogue.WorkflowFacts.PreviousRefusals]);
    }
}
