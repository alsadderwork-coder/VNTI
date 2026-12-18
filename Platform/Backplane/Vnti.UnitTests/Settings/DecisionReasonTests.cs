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
