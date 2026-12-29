using System.Text.Json;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Applications;
using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Messaging;

namespace Vnti.UnitTests.Trips;

/// <summary>ADR-074: entry types sold at trip time, and the application's main status and sub status.</summary>
public sealed class EntryRightRulesTests
{
    private static readonly DateTimeOffset Issued = new(2026, 12, 22, 9, 0, 0, TimeSpan.Zero);

    private static ProductDefinition Seed(string country)
    {
        using var file = JsonDocument.Parse(File.ReadAllText(TestSeeds.Pack(country)));
        return ProductDefinition.Parse(file.RootElement.GetProperty("definition").GetRawText());
    }

    private static EntryTypeDefinition Tourist(int? validDays = 30) =>
        new("tourist-30", LocalText.Of(("en", "Tourist"), ("ar", "سياحة")), ["JOR", "SYR"], 15500, Entries: 1, StayDays: 30, ValidDays: validDays);

    [Fact]
    public void Jamaica_sells_entry_rights_to_Jordanian_and_Syrian_nationals_only()
    {
        var jm = Seed("JM");
        Assert.Empty(jm.Validate());
        Assert.False(jm.TakesPayment);
        Assert.Equal(["tourist-30", "business-multi"], EntryTypeDefinition.For(jm.EntryTypes, "JOR").Select(t => t.Code));
        Assert.Empty(EntryTypeDefinition.For(jm.EntryTypes, "TTO"));
        Assert.Empty(EntryTypeDefinition.For(jm.EntryTypes, null));
        Assert.Equal(jm.EntryTypes, jm.ToPublication(null).EntryTypes);
    }

    [Fact]
    public void Trinidad_charges_nothing_at_application_and_sells_its_demo_fee_at_trip_time()
    {
        // Ahmad 22 December 2026: a destination charges only when the traveller asks for trip clearance.
        var tt = Seed("TT");
        Assert.Empty(tt.Validate());
        Assert.False(tt.TakesPayment);
        var visitor = Assert.Single(EntryTypeDefinition.For(tt.EntryTypes, "JOR"));
        Assert.Equal(("visitor-90", 200m, 1), (visitor.Code, visitor.Fee, visitor.Entries!.Value));
        Assert.Empty(EntryTypeDefinition.For(tt.EntryTypes, "JAM"));
    }

    [Fact]
    public void An_entry_right_never_outlives_the_pre_clearance()
    {
        var preclearance = Issued.AddDays(10);
        Assert.Equal(Issued.AddDays(30), Tourist().ValidUntil(Issued, null));
        Assert.Equal(preclearance, Tourist().ValidUntil(Issued, preclearance));
        Assert.Equal(Issued.AddDays(200), Tourist(validDays: null).ValidUntil(Issued, Issued.AddDays(200)));
    }

    [Fact]
    public void Entry_types_are_checked()
    {
        Assert.Empty(EntryTypeDefinition.Validate([Tourist()], "en"));
        Assert.Contains(EntryTypeDefinition.Validate([Tourist() with { Code = "Tourist 30" }], "en"), p => p.Contains("lower-case", StringComparison.Ordinal));
        Assert.Contains(EntryTypeDefinition.Validate([Tourist() with { Nationalities = ["JO"] }], "en"), p => p.Contains("three-letter", StringComparison.Ordinal));
        Assert.Contains(EntryTypeDefinition.Validate([Tourist() with { Fee = -1 }], "en"), p => p.Contains("negative fee", StringComparison.Ordinal));
        Assert.Contains(EntryTypeDefinition.Validate([Tourist() with { Entries = 0 }], "en"), p => p.Contains("1 to 99 entries", StringComparison.Ordinal));
        Assert.Contains(EntryTypeDefinition.Validate([Tourist(), Tourist()], "en"), p => p.Contains("used twice", StringComparison.Ordinal));
        Assert.Contains(EntryTypeDefinition.Validate([Tourist()], "fr"), p => p.Contains("label in fr", StringComparison.Ordinal));
    }

    [Fact]
    public void The_home_approval_takes_the_application_fee_and_no_entry_types()
    {
        using var file = JsonDocument.Parse(File.ReadAllText(TestSeeds.Pack("JO")));
        var home = file.RootElement.GetProperty("pack").GetProperty("products").EnumerateArray().Single();
        var definition = ProductDefinition.Parse(home.GetProperty("definition").GetRawText());
        Assert.Empty(definition.Validate());
        Assert.Equal(20, FeeCalculator.Quote(definition, false).Total);
        Assert.Contains((definition with { EntryTypes = [Tourist()] }).Validate(), p => p.Contains("belong to destination services", StringComparison.Ordinal));
    }

    private static SubmissionPart Home(DraftStatus status) => new(DraftRole.HomeApproval, status, Gate: true);

    private static SubmissionPart Destination(DraftStatus status, bool waits = false) => new(DraftRole.Destination, status, Gate: false, WaitsOnTraveller: waits);

    public static TheoryData<DraftStatus, DraftStatus[], SubmissionMainStatus, SubmissionSubStatus> Cases => new()
    {
        { DraftStatus.PaymentRequired, [DraftStatus.WaitingForApproval, DraftStatus.WaitingForApproval], SubmissionMainStatus.InProgress, SubmissionSubStatus.Draft },
        { DraftStatus.InAssessment, [DraftStatus.WaitingForApproval, DraftStatus.PaymentRequired], SubmissionMainStatus.InProgress, SubmissionSubStatus.AwaitingPayment },
        { DraftStatus.InAssessment, [DraftStatus.WaitingForApproval, DraftStatus.WaitingForApproval], SubmissionMainStatus.InProgress, SubmissionSubStatus.FirstApprovalReview },
        { DraftStatus.Granted, [DraftStatus.InAssessment, DraftStatus.InAssessment], SubmissionMainStatus.InProgress, SubmissionSubStatus.UnderReview },
        { DraftStatus.Granted, [DraftStatus.Granted, DraftStatus.InAssessment], SubmissionMainStatus.InProgress, SubmissionSubStatus.PartiallyApproved },
        { DraftStatus.Granted, [DraftStatus.Granted, DraftStatus.InformationRequested], SubmissionMainStatus.InProgress, SubmissionSubStatus.ActionNeeded },
        { DraftStatus.Granted, [DraftStatus.Granted, DraftStatus.PaymentRequired], SubmissionMainStatus.InProgress, SubmissionSubStatus.AwaitingPayment },
        { DraftStatus.Granted, [DraftStatus.Granted, DraftStatus.Granted], SubmissionMainStatus.Completed, SubmissionSubStatus.Approved },
        { DraftStatus.Granted, [DraftStatus.Granted, DraftStatus.Refused], SubmissionMainStatus.Completed, SubmissionSubStatus.PartiallyApproved },
        { DraftStatus.Granted, [DraftStatus.Granted, DraftStatus.Revoked], SubmissionMainStatus.Completed, SubmissionSubStatus.PartiallyApproved },
        { DraftStatus.Granted, [DraftStatus.Refused, DraftStatus.Refused], SubmissionMainStatus.Completed, SubmissionSubStatus.Refused },
        { DraftStatus.Refused, [DraftStatus.NotForwarded, DraftStatus.NotForwarded], SubmissionMainStatus.Completed, SubmissionSubStatus.Refused },
        { DraftStatus.Granted, [DraftStatus.Expired, DraftStatus.Expired], SubmissionMainStatus.Completed, SubmissionSubStatus.Expired },
        { DraftStatus.Withdrawn, [DraftStatus.Withdrawn, DraftStatus.Withdrawn], SubmissionMainStatus.Completed, SubmissionSubStatus.Withdrawn },
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public void Main_status_waits_for_every_country_and_the_sub_status_says_how_it_ended(DraftStatus home, DraftStatus[] destinations, SubmissionMainStatus main, SubmissionSubStatus sub)
    {
        var parts = new List<SubmissionPart> { Home(home) };
        parts.AddRange(destinations.Select(d => Destination(d)));
        Assert.Equal((main, sub), SubmissionStatusRules.Progress(parts));
    }

    [Fact]
    public void A_country_added_by_amendment_reopens_a_completed_application()
    {
        var completed = new List<SubmissionPart> { Home(DraftStatus.Granted), Destination(DraftStatus.Granted) };
        Assert.Equal((SubmissionMainStatus.Completed, SubmissionSubStatus.Approved), SubmissionStatusRules.Progress(completed));
        completed.Add(Destination(DraftStatus.InAssessment));
        Assert.Equal((SubmissionMainStatus.InProgress, SubmissionSubStatus.PartiallyApproved), SubmissionStatusRules.Progress(completed));
    }
}
