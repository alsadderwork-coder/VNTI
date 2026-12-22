using System.Text.Json;
using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Messaging;

namespace Vnti.UnitTests.Catalogue;

/// <summary>ADR-059: forms per applicant nationality and services that take no payment.</summary>
public sealed class ApplicantFormTests
{
    private static ProductDefinition Seed(string country = "JM")
    {
        using var file = JsonDocument.Parse(File.ReadAllText(TestSeeds.Pack(country)));
        var seed = ProductDefinition.Parse(file.RootElement.GetProperty("definition").GetRawText());
        return country == "JM" ? TestSeeds.Paid(seed) : seed;
    }

    private static LocalText En(string text) => LocalText.Of(("en", text), ("ar", text));

    internal static FormLayout Layout(string lookup = "purpose") => new(
    [
        new FormRow("r1", 1, [new FormColumn("c1", [new FormControl("heading", FormControlKinds.Heading, En("Employment"))])]),
        new FormRow("r2", 2,
        [
            new FormColumn("c2", [new FormControl("employer", FormControlKinds.Textbox, En("Employer"), Required: true)]),
            new FormColumn("c3", [new FormControl("since", FormControlKinds.Datepicker, En("Employed since"))],
                [new FormRow("r3", 1, [new FormColumn("c4", [new FormControl("confirm", FormControlKinds.Toggle, En("I confirm"), Required: true)])])]),
        ]),
        new FormRow("r4", 1, [new FormColumn("c5", [new FormControl("kind", FormControlKinds.ComboList, En("Kind"), Lookup: lookup)])]),
    ]);

    private static ProductDefinition WithForms(params ApplicantForm[] forms)
    {
        var seed = Seed();
        var lookups = new Dictionary<string, IReadOnlyList<LookupOption>>(seed.Lookups ?? new Dictionary<string, IReadOnlyList<LookupOption>>())
        {
            ["purpose"] = [new LookupOption("work", En("Work")), new LookupOption("study", En("Study"))],
        };
        return seed with { Lookups = lookups, Forms = forms };
    }

    [Fact]
    public void A_form_is_picked_by_nationality_and_the_default_form_covers_the_rest()
    {
        var definition = WithForms(new ApplicantForm("SYR-FORM", ["SYR"], En("Syrian applicants"), Layout()), new ApplicantForm("GENERAL", null, En("Everyone else"), Layout()));
        TestSeeds.AssertValidButForApplicationFees(definition);
        Assert.Equal("SYR-FORM", definition.FormFor("SYR")!.Code);
        Assert.Equal("GENERAL", definition.FormFor("JOR")!.Code);

        var questions = definition.QuestionsFor("SYR");
        Assert.Equal(definition.Questions.Count + 4, questions.Count);
        Assert.DoesNotContain(questions, q => q.Id == "heading");
        Assert.Equal(QuestionDefinition.Choice, questions.Single(q => q.Id == "kind").Kind);
        Assert.Equal(QuestionDefinition.Date, questions.Single(q => q.Id == "since").Kind);
        Assert.True(questions.Single(q => q.Id == "employer").Required);
    }

    [Fact]
    public void Without_a_default_form_other_nationalities_get_none()
    {
        var definition = WithForms(new ApplicantForm("SYR-FORM", ["SYR"], En("Syrian applicants"), Layout()));
        Assert.Null(definition.FormFor("JOR"));
        Assert.Equal(definition.Questions.Count, definition.QuestionsFor("JOR").Count);
        Assert.Null(definition.FormFor(null));
    }

    [Fact]
    public void Forms_are_rejected_when_nationalities_overlap_or_the_design_is_wrong()
    {
        var overlap = WithForms(new ApplicantForm("A1", ["SYR"], En("A"), Layout()), new ApplicantForm("B1", ["SYR"], En("B"), Layout()));
        Assert.Contains(overlap.Validate(), p => p.Contains("SYR has more than one applicant form"));

        var twoDefaults = WithForms(new ApplicantForm("A1", null, En("A"), Layout()), new ApplicantForm("B1", [], En("B"), Layout()));
        Assert.Contains(twoDefaults.Validate(), p => p.Contains("every other nationality"));

        var unknownLookup = WithForms(new ApplicantForm("A1", null, En("A"), Layout("missing")));
        Assert.Contains(unknownLookup.Validate(), p => p.Contains("names one of the service's lookups"));

        var unresolved = WithForms(new ApplicantForm("A1", ["SYR"]));
        Assert.Contains(unresolved.Validate(), p => p.Contains("has no layout"));

        var tooWide = new FormLayout([new FormRow("r", 5, [.. Enumerable.Range(0, 5).Select(i => new FormColumn($"c{i}", [new FormControl($"t{i}", FormControlKinds.Textbox, En("T"))]))])]);
        Assert.Contains(tooWide.Validate("f", "en", null), p => p.Contains("1 to 4 columns"));

        var duplicate = new FormLayout([new FormRow("r", 2, [new FormColumn("a", [new FormControl("x", FormControlKinds.Textbox, En("X"))]), new FormColumn("b", [new FormControl("x", FormControlKinds.Textarea, En("Y"))])])]);
        Assert.Contains(duplicate.Validate("f", "en", null), p => p.Contains("used twice"));

        var requiredHeading = new FormLayout([new FormRow("r", 1, [new FormColumn("a", [new FormControl("h", FormControlKinds.Heading, En("H"), Required: true), new FormControl("t", FormControlKinds.Textbox, En("T"))])])]);
        Assert.Contains(requiredHeading.Validate("f", "en", null), p => p.Contains("heading cannot be required"));

        FormRow Deep(int depth) => new($"r{depth}", 1, [new FormColumn($"c{depth}", [new FormControl($"t{depth}", FormControlKinds.Textbox, En("T"))], depth < 3 ? [Deep(depth + 1)] : null)]);
        Assert.Contains(new FormLayout([Deep(1)]).Validate("f", "en", null), p => p.Contains("nest at most"));
    }

    [Fact]
    public void A_control_may_not_reuse_a_question_id()
    {
        // ADR-063: the seeded pre-clearance asks no questions; give it one to clash with.
        var seed = Seed() with { Questions = [new QuestionDefinition("purpose", "Purpose of travel", QuestionDefinition.Text, true)] };
        var clash = new FormLayout([new FormRow("r", 1, [new FormColumn("c", [new FormControl(seed.Questions[0].Id, FormControlKinds.Textbox, En("T"))])])]);
        Assert.Contains((seed with { Forms = [new ApplicantForm("A1", null, En("A"), clash)] }).Validate(), p => p.Contains("also a question"));
    }

    [Theory]
    [InlineData("since", "2026-02-30", false)]
    [InlineData("since", "2026-02-28", true)]
    [InlineData("confirm", "no", false)]
    [InlineData("confirm", "yes", true)]
    [InlineData("confirm", "maybe", false)]
    public void Answers_are_checked_by_control_kind(string id, string value, bool accepted)
    {
        var answers = new Dictionary<string, string> { ["employer"] = "Synthetic Ltd", [id] = value };
        Assert.Equal(accepted, Layout().InvalidAnswer(answers) is null);
    }

    [Fact]
    public void A_service_that_takes_no_payment_is_quoted_at_zero_on_both_sides()
    {
        var seed = Seed();
        Assert.True(FeeCalculator.Quote(seed, false).Total > 0);

        var free = seed with { PaymentRequired = false };
        TestSeeds.AssertValidButForApplicationFees(free);
        var quote = FeeCalculator.Quote(free, false);
        Assert.Equal(0, quote.Total);
        Assert.Empty(quote.Lines);

        var publication = free.ToPublication(new PlatformFeeSnapshot("Platform fee", 20, null, "2026-12"));
        Assert.False(publication.TakesPayment);
        Assert.Equal(0, FeeCalculator.Quote(publication, false).Total);

        // A free service has no fee due at a payment step.
        Assert.Contains((free with { FeeDue = FeeDueStages.Workflow }).Validate(), p => p.Contains("takes no payment"));
    }

    [Fact]
    public void A_publication_carries_its_forms_and_the_home_checks_them_again()
    {
        var definition = WithForms(new ApplicantForm("SYR-FORM", ["SYR"], En("Syrian applicants"), Layout()));
        var publication = ProductDefinition.Parse(definition.ToJson()).ToPublication();
        Assert.Empty(publication.ContentProblems());
        Assert.Equal("SYR-FORM", publication.FormFor("SYR")!.Code);
        Assert.Equal(definition.QuestionsFor("SYR").Count, publication.QuestionsFor("SYR").Count);

        var hostile = publication with { Forms = [new ApplicantForm("SYR-FORM", ["SYR"], En("x"), new FormLayout([new FormRow("r", 1, [new FormColumn("c", [new FormControl("t", "script", En("T"))])])]))] };
        Assert.Contains(hostile.ContentProblems(), p => p.Contains("unknown kind"));
    }
}
