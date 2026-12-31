using System.Buffers.Text;
using Vnti.Wallet.Core.Texts;
using Vnti.Wallet.Core.Traveller;

namespace Vnti.UnitTests.Wallet;

/// <summary>What the app decides in the guided application, the same as the portal (ADR-079).</summary>
public class ApplicationRulesTests
{
    private static readonly DateTimeOffset Now = new(2027, 3, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly HashSet<string> None = [];

    [Fact]
    public void A_member_countrys_citizen_is_not_offered_their_own_country()
    {
        CatalogueItem[] catalogue = [Service("JO"), Service("JM"), Service("TT")];
        var first = new FirstApprovalPreview("home", "JO", "JO-PRECLEARANCE", "Pre-clearance");
        Assert.Equal(["JM", "TT"], ApplicationRules.Offered(catalogue, [], first).Select(c => c.Destination));
        Assert.Equal(["TT"], ApplicationRules.Offered(catalogue, [], first, ["JM"]).Select(c => c.Destination));
        Assert.Equal(["JO", "JM", "TT"], ApplicationRules.Offered(catalogue, [], new FirstApprovalPreview("none", null, null, null)).Select(c => c.Destination));
    }

    [Fact]
    public void A_lanes_only_country_is_offered_only_for_its_lanes()
    {
        CountryProfileView[] countries = [new("BB", "lanesOnly", "BRB")];
        Assert.Empty(ApplicationRules.Offered([Service("BB")], countries, null));
        Assert.Single(ApplicationRules.Offered([Service("BB", kind: "laneEnrolment")], countries, null));
    }

    [Fact]
    public void A_country_that_refused_can_be_asked_again()
    {
        var open = Submission(Line("JM", "Granted"), Line("TT", "Refused"), Line("JO", "Granted") with { Role = "HomeApproval" });
        Assert.Equal(["JM"], ApplicationRules.Included(open));
        Assert.Empty(ApplicationRules.Included(null));
    }

    [Fact]
    public void A_document_is_asked_once_and_required_only_for_the_chosen_countries_that_get_it()
    {
        CatalogueItem[] asking =
        [
            Service("JM", new AttachmentRequirement("bank", Label("Bank statement"), Required: true, MediaTypes: ["application/pdf", "image/jpeg"], MaxSizeKb: 2048)),
            Service("TT", new AttachmentRequirement("bank", Label("Bank statement"), Required: false, MediaTypes: ["application/pdf"], MaxSizeKb: 1024)),
        ];
        var need = Assert.Single(ApplicationRules.Documents(asking, new HashSet<string> { "JM" }, None));
        Assert.True(need.Required);
        Assert.Equal(["application/pdf"], need.MediaTypes);
        Assert.Equal(1024, need.MaxSizeKb);
        Assert.False(Assert.Single(ApplicationRules.Documents(asking, new HashSet<string> { "TT" }, None)).Required);
        Assert.False(Assert.Single(ApplicationRules.Documents(asking, new HashSet<string> { "JM" }, new HashSet<string> { "JM:bank" })).Required);
        Assert.Equal("JM", Assert.Single(ApplicationRules.Withheld(asking, new HashSet<string> { "JM:bank" })).Destination);
    }

    [Fact]
    public void The_form_of_the_nationality_comes_before_the_general_one()
    {
        ApplicantFormView[] forms = [new("general"), new("jordan", ["JOR"])];
        Assert.Equal("jordan", ApplicationRules.FormFor(forms, "JOR")?.Code);
        Assert.Equal("general", ApplicationRules.FormFor(forms, "SYR")?.Code);
        Assert.Null(ApplicationRules.FormFor([new("jordan", ["JOR"])], "SYR"));
    }

    [Fact]
    public void Required_questions_and_form_fields_need_an_answer()
    {
        var layout = new FormLayoutView([new FormRowView("r", [new FormColumnView("c", [], [new FormRowView("n", [new FormColumnView("d", [new FormControlView("job", "text", Label("Job"), Required: true)])])])])]);
        var service = Service("JM").Publication with { Questions = [new QuestionDefinition("visit", "Visited before?", "boolean", true)], Forms = [new ApplicantFormView("general", Layout: layout)] };
        Assert.True(ApplicationRules.HasQuestions(service, "JOR"));
        Assert.False(ApplicationRules.Answered(service, "JOR", new Dictionary<string, string> { ["visit"] = "no" }));
        Assert.True(ApplicationRules.Answered(service, "JOR", new Dictionary<string, string> { ["visit"] = "no", ["job"] = "Teacher" }));
    }

    [Fact]
    public void A_passport_without_a_chip_needs_the_picture_of_its_page()
    {
        var passport = new DocumentView(Guid.NewGuid(), "P", "SYR", "***1", new DateOnly(2030, 1, 1), "Active", "NotRead", Now);
        // ADR-083: a passport with a chip is ready when the chip was read, and is not asked for again after the identity check.
        Assert.False(ApplicationRules.PassportReady(Profile("Incomplete", passport)));
        Assert.True(ApplicationRules.PassportReady(Profile("Incomplete", passport with { ChipRead = true })));
        Assert.True(ApplicationRules.PassportReady(Profile("Active", passport)));
        // ADR-086: a new application reads it again.
        Assert.False(ApplicationRules.PassportReady(Profile("Active", passport) with { IdentityCheckDue = true }));
        Assert.True(ApplicationRules.PassportReady(Profile("Active", passport with { ChipRead = true }) with { IdentityCheckDue = true }));
        Assert.False(ApplicationRules.PassportReady(Profile("Incomplete", passport with { WithoutChip = true })));
        Assert.True(ApplicationRules.PassportReady(Profile("Incomplete", passport with { WithoutChip = true, HasPagePicture = true })));
        Assert.False(ApplicationRules.PassportReady(Profile("Incomplete", passport with { Status = "Removed" })));
        Assert.True(ApplicationRules.UnderReview(Profile("DocumentReview")));
    }

    [Fact]
    public void A_failed_check_names_the_latest_result_of_each_kind()
    {
        var texts = TextCatalogue.For("en");
        var profile = Profile("IdentityPending") with
        {
            Evidence =
            [
                Check("Liveness", "Failed", Now.AddHours(-2)),
                Check("Liveness", "Passed", Now),
                Check("DocumentAuthenticity", "Failed", Now) with { ReasonCode = "not-on-register" },
            ],
        };
        var lines = ApplicationRules.IdentityProblem(profile, texts);
        Assert.Equal(2, lines.Count);
        Assert.Contains(texts.T("profile.identity.why.DocumentAuthenticity.not-on-register"), lines[1], StringComparison.Ordinal);
        Assert.Empty(ApplicationRules.IdentityProblem(profile with { Status = "Active" }, texts));
        Assert.Empty(ApplicationRules.IdentityProblem(profile with { Status = "DocumentReview" }, texts));
        // ADR-086: a repeated check that failed is said, although the profile stays verified.
        Assert.Equal(lines, ApplicationRules.IdentityProblem(profile with { Status = "Active", CheckPassed = false }, texts));
    }

    [Fact]
    public void A_selfie_needs_a_passport_photo_to_compare_it_with()
    {
        var passport = new DocumentView(Guid.NewGuid(), "P", "JOR", "***1", new DateOnly(2030, 1, 1), "Active", "NotRead", Now);
        ProfileView With(DocumentView d, string status = "IdentityPending") => Profile(status, d) with { Personal = new PersonalDetails("SYNTHETIC", "RANA", new DateOnly(1990, 1, 1), "JOR", FullName: "SYNTHETIC RANA") };
        Assert.False(ApplicationRules.CanCheckIdentity(With(passport)));
        Assert.True(ApplicationRules.CanCheckIdentity(With(passport with { ChipRead = true })));
        Assert.False(ApplicationRules.CanCheckIdentity(With(passport with { WithoutChip = true })));
        Assert.True(ApplicationRules.CanCheckIdentity(With(passport with { WithoutChip = true, HasPagePicture = true })));
        Assert.False(ApplicationRules.CanCheckIdentity(With(passport with { ChipRead = true }, "DocumentReview")));
        // ADR-086: a repeated check starts with the chip, unless it was just read for a new application.
        Assert.True(ApplicationRules.CanCheckIdentity(With(passport, "Active")));
        Assert.True(ApplicationRules.ChipFirst(With(passport with { ChipRead = true }, "Active")));
        Assert.True(ApplicationRules.ChipFirst(With(passport, "Active") with { IdentityCheckDue = true }));
        Assert.False(ApplicationRules.ChipFirst(With(passport with { ChipRead = true }, "Active") with { IdentityCheckDue = true }));
        Assert.False(ApplicationRules.ChipFirst(With(passport with { ChipRead = true })));
        Assert.False(ApplicationRules.ChipFirst(With(passport with { WithoutChip = true, HasPagePicture = true }, "Active")));
        Assert.False(ApplicationRules.CanCheckIdentity(Profile("Incomplete", passport with { ChipRead = true })));
    }

    [Fact]
    public void What_did_not_block_the_check_is_not_a_reason_and_the_name_is_named_once()
    {
        var texts = TextCatalogue.For("en");
        var profile = Profile("CorrectionRequired") with
        {
            Evidence =
            [
                Check("ChipPassiveAuthentication", "Inconclusive", Now) with { ReasonCode = "not-checkable", Informative = true },
                Check("DocumentDataMatch", "Failed", Now) with { Mismatches = ["surname", "givenNames"] },
            ],
        };
        var lines = ApplicationRules.IdentityProblem(profile, texts);
        Assert.Equal(2, lines.Count);
        Assert.Equal(texts.T("profile.identity.mismatch", ("fields", texts.T("profile.identity.field.name"))), lines[1]);
    }

    [Theory]
    [InlineData("number-differs")]
    [InlineData("not-checkable")]
    [InlineData(null)]
    public void A_chip_that_did_not_pass_is_named_once_and_not_as_a_wrong_number_or_country(string? reason)
    {
        var texts = TextCatalogue.For("en");
        var document = Check("DocumentAuthenticity", "Failed", Now) with { Provider = "vnti-home" };
        var profile = Profile("CorrectionRequired") with { Evidence = [Check("ChipPassiveAuthentication", "Failed", Now) with { ReasonCode = reason }, document] };
        var lines = ApplicationRules.IdentityProblem(profile, texts);
        Assert.Equal(2, lines.Count);
        Assert.Contains(texts.T($"profile.identity.why.ChipPassiveAuthentication{(reason is null ? null : $".{reason}")}"), lines[1], StringComparison.Ordinal);

        // The issuing country's register is another check, and keeps its own line.
        Assert.Equal(3, ApplicationRules.IdentityProblem(profile with { Evidence = [profile.Evidence[0], document with { Provider = "issuer" }] }, texts).Count);
    }

    [Fact]
    public void A_country_is_renewed_once_from_90_days_before_the_end()
    {
        var soon = Line("JM", "Granted") with { ValidUntil = Now.AddDays(90) };
        var later = Line("TT", "Granted") with { ValidUntil = Now.AddDays(91) };
        var expired = Line("BB", "Expired");
        Assert.Equal(["JM", "BB"], ApplicationRules.Renewable(Submission(soon, later, expired), Now).Select(d => d.Destination));
        Assert.Equal(["BB"], ApplicationRules.Renewable(Submission(soon, expired, Line("JM", "InReview") with { RenewsDraftId = soon.Id }), Now).Select(d => d.Destination));
        Assert.Equal(["JM"], ApplicationRules.Renewable(Submission(soon, Line("JM", "Withdrawn") with { RenewsDraftId = soon.Id }), Now).Select(d => d.Destination));
    }

    [Fact]
    public void The_list_of_applications_says_what_waits_for_the_traveller()
    {
        var home = Line("JO", "PaymentRequired") with { Role = "HomeApproval", CheckoutUrl = "https://pay.test/1" };
        var sub = Submission(Line("JM", "RequiresRelink"), home, Line("TT", "Granted") with { ValidUntil = Now.AddDays(10) }, Line("BB", "PaymentRequired")) with { Open = true };
        Assert.Equal([("payment", "JO"), ("relink", "JM"), ("renew", "TT")], ApplicationRules.Waiting(sub, Now).Select(w => (w.Kind, w.Line.Destination)));
        Assert.Equal(["JM", "TT", "BB"], ApplicationRules.CountriesOf(sub));
        Assert.Equal([sub.FirstApprover], ApplicationRules.CountriesOf(sub with { Applications = [home] }));
    }

    [Fact]
    public void The_indicative_total_has_the_platform_fee_only_when_the_country_charges()
    {
        var service = Service("JM").Publication with
        {
            Fees = [new FeeLineDefinition("base", "Fee", 50, "always"), new FeeLineDefinition("fast", "Expedited", 25, "expedited")],
            PlatformFee = new PlatformFeeSnapshot("Platform", 10, 15, "1"),
        };
        Assert.Equal(60, ApplicationRules.IndicativeTotal(service));
        Assert.Equal(90, ApplicationRules.IndicativeTotal(service, expedited: true));
        Assert.Equal(0, ApplicationRules.IndicativeTotal(service with { PaymentRequired = false }));
        Assert.Equal(0, ApplicationRules.IndicativeTotal(service with { Fees = [] }));
    }

    [Theory]
    [InlineData("https://pay.test/checkout/c1", false)]
    [InlineData("https://pay.test/checkout/c1?paid=c1", false)]
    [InlineData("https://travel.test/applications", true)]
    [InlineData("https://travel.test:8443/applications", false)]
    [InlineData("https://other.test/back?x=1&paid=c1", true)]
    [InlineData("https://bank.test/3ds", false)]
    public void The_payment_page_closes_on_the_way_back_to_the_portal(string address, bool back) =>
        Assert.Equal(back, PaymentReturn.IsBack(new Uri(address), "https://pay.test/checkout/c1", "https://travel.test"));

    [Fact]
    public void A_signed_authorisation_shows_its_number_and_claims()
    {
        var payload = Base64Url.EncodeToString("""{"iss":"https://tt.test","sub":"Zoë","vnti_authz":{"number":"TT-2026-000123"}}"""u8);
        var (number, claims) = ApplicationRules.Authorisation($"e30.{payload}.c2ln")!.Value;
        Assert.Equal("TT-2026-000123", number);
        Assert.Contains("Zoë", claims, StringComparison.Ordinal);
        Assert.Equal(string.Empty, ApplicationRules.Authorisation($"e30.{Base64Url.EncodeToString("{}"u8)}.c2ln")!.Value.Number);
        Assert.Null(ApplicationRules.Authorisation(null));
        Assert.Null(ApplicationRules.Authorisation("not a credential"));
        Assert.Null(ApplicationRules.Authorisation("e30.!!!.c2ln"));
        Assert.Null(ApplicationRules.Authorisation($"e30.{Base64Url.EncodeToString("[]"u8)}.c2ln"));
    }

    [Fact]
    public void The_traveller_is_told_when_an_approval_is_suspended_revoked_or_valid_again()
    {
        var submission = Submission(Line("JM", "Suspended"), Line("TT", "Granted"), Line("BB", "Granted") with { ReinstatedAt = Now }, Line("JO", "Revoked") with { Role = "HomeApproval" });
        Assert.Equal([("revoked", "JO"), ("suspended", "JM"), ("reinstated", "BB")], ApplicationRules.ApprovalChanges(submission).Select(c => (c.Kind, c.Line.Destination)));
    }

    [Fact]
    public void A_trip_without_an_answer_is_told_only_after_the_arrival_day()
    {
        var day = new DateOnly(2027, 3, 1);
        var trip = new TripView(Guid.NewGuid(), Guid.NewGuid(), "JM", null, "air", null, null, day, null, "checking", [], null, Now);
        Assert.False(ApplicationRules.Unanswered(trip, day));
        Assert.True(ApplicationRules.Unanswered(trip, day.AddDays(1)));
        Assert.False(ApplicationRules.Unanswered(trip with { Status = "clear" }, day.AddDays(1)));
    }

    [Fact]
    public void The_paid_checkout_is_confirming_until_the_country_says_so()
    {
        Assert.Equal("c1", PaymentReturn.Paid(new Uri("https://travel.test/applications?paid=c1")));
        Assert.Null(PaymentReturn.Paid(new Uri("https://travel.test/applications?paid=")));
        Assert.True(ApplicationRules.IsConfirming("c1", "https://pay.test/checkout/c1"));
        Assert.False(ApplicationRules.IsConfirming("c1", "https://pay.test/checkout/c2"));
        Assert.False(ApplicationRules.IsConfirming(null, "https://pay.test/checkout/c1"));
    }

    [Fact]
    public void The_page_says_when_the_first_renewal_opens_only_when_nothing_can_be_renewed_yet()
    {
        var jm = Line("JM", "Granted") with { ValidUntil = Now.AddDays(200) };
        var tt = Line("TT", "Granted") with { ValidUntil = Now.AddDays(100) };
        Assert.Equal(Now.AddDays(10), ApplicationRules.RenewalOpens(Submission(jm, tt), Now));
        Assert.Equal(Now.AddDays(110), ApplicationRules.RenewalOpens(Submission(jm, tt, Line("TT", "InReview") with { RenewsDraftId = tt.Id }), Now));
        Assert.Null(ApplicationRules.RenewalOpens(Submission(jm, tt with { ValidUntil = Now.AddDays(5) }), Now));
        Assert.Null(ApplicationRules.RenewalOpens(Submission(Line("JM", "InReview")), Now));
        Assert.Null(ApplicationRules.RenewalOpens(Submission(jm) with { Open = false }, Now));
    }

    [Fact]
    public void A_country_can_be_added_until_every_member_is_in_the_application()
    {
        CatalogueItem[] catalogue = [Service("JO"), Service("JM"), Service("TT")];
        var first = new FirstApprovalPreview("home", "JO", "JO-PRECLEARANCE", "Pre-clearance");
        Assert.True(ApplicationRules.CanAddCountry(catalogue, [], first, Submission(Line("JM", "InReview"))));
        Assert.False(ApplicationRules.CanAddCountry(catalogue, [], first, Submission(Line("JM", "Granted"), Line("TT", "InReview"))));
        Assert.Null(ApplicationRules.CanAddCountry([], [], first, Submission(Line("JM", "InReview"))));
        Assert.Null(ApplicationRules.CanAddCountry(catalogue, [], first, Submission(Line("JM", "InReview")) with { Open = false }));
        Assert.Null(ApplicationRules.CanAddCountry(catalogue, [], first, null));
    }

    [Fact]
    public void Trips_are_upcoming_until_the_day_of_arrival_is_over_or_they_are_cancelled()
    {
        var today = new DateOnly(2027, 3, 1);
        TripView Trip(int days, string status = "clear") => new(Guid.NewGuid(), Guid.NewGuid(), "JM", null, "air", null, null, today.AddDays(days), null, status, [], null, Now);
        var (upcoming, past) = ApplicationRules.SortTrips([Trip(9), Trip(0), Trip(-9), Trip(3, "cancelled"), Trip(-1)], today);
        Assert.Equal([0, 9], upcoming.Select(t => t.ArrivalDate.DayNumber - today.DayNumber));
        Assert.Equal([3, -1, -9], past.Select(t => t.ArrivalDate.DayNumber - today.DayNumber));
    }

    [Fact]
    public void The_terms_are_read_as_headings_and_paragraphs() =>
        Assert.Equal([(true, "Fees"), (false, "One\ntwo"), (false, "Three"), (true, "Data"), (false, "Four")],
            ApplicationRules.TermsBlocks("## Fees\n One\r\ntwo\n\n\nThree\n## Data\nFour\n"));

    [Fact]
    public void The_fees_name_each_country_that_charges_the_home_country_first()
    {
        var charging = Service("JM");
        charging = charging with { Publication = charging.Publication with { Fees = [new FeeLineDefinition("base", "Fee", 50, "always")] } };
        var own = new FirstApprovalPreview("home", "JO", "JO-PRECLEARANCE", "Pre-clearance", Publication: charging.Publication with { Currency = "JOD" });
        Assert.Equal([("JO", 50m, "JOD"), ("JM", 50m, "USD")], ApplicationRules.FeesOf(own, [charging, Service("TT")], "JOR"));
        Assert.Empty(ApplicationRules.FeesOf(new FirstApprovalPreview("none", null, null, null), [Service("TT")], null));
    }

    private static Dictionary<string, string> Label(string text) => new() { ["en"] = text };

    private static CatalogueItem Service(string country, AttachmentRequirement? document = null, string? kind = null) =>
        new(country, $"{country}-PRECLEARANCE", 1, "Pre-clearance", new Publication("Pre-clearance", "USD", [], [], 365, 30, false, Kind: kind, Attachments: document is null ? null : [document]));

    private static DraftView Line(string country, string status) =>
        new(Guid.NewGuid(), Guid.NewGuid(), country, $"{country}-PRECLEARANCE", 1, false, status, null, null, null, null, null, null, Now, Now, null);

    private static SubmissionView Submission(params DraftView[] lines) =>
        new(Guid.NewGuid(), "home", "JO", "single", "Open", null, null, Now, lines, Open: true);

    private static ProfileView Profile(string status, params DocumentView[] documents) => new(Guid.NewGuid(), status, null, documents, []);

    private static EvidenceView Check(string kind, string outcome, DateTimeOffset at) => new(Guid.NewGuid(), null, kind, outcome, null, "test", at);
}
