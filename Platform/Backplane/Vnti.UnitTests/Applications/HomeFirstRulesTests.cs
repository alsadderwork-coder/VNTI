using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Applications;
using Vnti.Core.Services.Assessments;
using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Messaging;
using Vnti.Infra.Services.Attachments;

namespace Vnti.UnitTests.Applications;

/// <summary>ADR-049: submission statuses, the risk matrix, currency conversion for one payment and merged documents.</summary>
public sealed class HomeFirstRulesTests
{
    private static SubmissionPart Gate(DraftStatus status) => new(DraftRole.HomeApproval, status, Gate: true);

    private static SubmissionPart Destination(DraftStatus status) => new(DraftRole.Destination, status, Gate: false);

    [Fact]
    public void The_submission_waits_for_the_home_country_then_for_the_destinations()
    {
        Assert.Equal((SubmissionInternalStatus.AwaitingPayment, SubmissionExternalStatus.PaymentRequired),
            SubmissionStatusRules.Compute([Gate(DraftStatus.PaymentRequired), Destination(DraftStatus.WaitingForApproval)]));
        Assert.Equal((SubmissionInternalStatus.AwaitingFirstApproval, SubmissionExternalStatus.InProgress),
            SubmissionStatusRules.Compute([Gate(DraftStatus.InAssessment), Destination(DraftStatus.WaitingForApproval)]));
        Assert.Equal((SubmissionInternalStatus.AwaitingDestinations, SubmissionExternalStatus.InProgress),
            SubmissionStatusRules.Compute([Gate(DraftStatus.Granted), Destination(DraftStatus.InAssessment), Destination(DraftStatus.Granted)]));
        Assert.Equal((SubmissionInternalStatus.AwaitingDestinations, SubmissionExternalStatus.ActionRequired),
            SubmissionStatusRules.Compute([Gate(DraftStatus.Granted), Destination(DraftStatus.InformationRequested)]));
    }

    [Fact]
    public void A_home_refusal_is_not_approved_and_a_mixed_result_is_completed()
    {
        Assert.Equal((SubmissionInternalStatus.FirstApprovalRefused, SubmissionExternalStatus.NotApproved),
            SubmissionStatusRules.Compute([Gate(DraftStatus.Refused), Destination(DraftStatus.NotForwarded)]));
        Assert.Equal((SubmissionInternalStatus.Completed, SubmissionExternalStatus.Completed),
            SubmissionStatusRules.Compute([Gate(DraftStatus.Granted), Destination(DraftStatus.Granted), Destination(DraftStatus.Refused)]));
        Assert.Equal((SubmissionInternalStatus.Completed, SubmissionExternalStatus.NotApproved),
            SubmissionStatusRules.Compute([Gate(DraftStatus.Granted), Destination(DraftStatus.Refused)]));
        Assert.Equal((SubmissionInternalStatus.Withdrawn, SubmissionExternalStatus.Withdrawn),
            SubmissionStatusRules.Compute([Gate(DraftStatus.Withdrawn), Destination(DraftStatus.NotForwarded)]));
    }

    [Fact]
    public void A_primary_country_counts_as_a_destination()
    {
        var primary = new SubmissionPart(DraftRole.Primary, DraftStatus.Granted, Gate: true);
        Assert.Equal(SubmissionInternalStatus.AwaitingDestinations, SubmissionStatusRules.Compute([primary, Destination(DraftStatus.InAssessment)]).Internal);
        Assert.Equal(SubmissionInternalStatus.Completed, SubmissionStatusRules.Compute([primary, Destination(DraftStatus.Granted)]).Internal);
    }

    private static readonly RiskMatrixSettings Matrix = new(
    [
        new RiskCriterion("first", "First visit", RiskAxes.Likelihood, 4, new ConditionGroup(Rules: [new ConditionRule("applicant.firstVisit", ConditionOperators.EqualTo, "true")])),
        new RiskCriterion("no-attestation", "No attestation", RiskAxes.Severity, 3, new ConditionGroup(Rules: [new ConditionRule("application.homeAttestation", ConditionOperators.EqualTo, "false")])),
    ]);

    [Fact]
    public void The_level_is_likelihood_times_severity_in_the_country_bands()
    {
        var none = RiskEvaluator.Evaluate(Matrix, new Dictionary<string, string?> { ["applicant.firstVisit"] = "false", ["application.homeAttestation"] = "true" });
        Assert.Equal((RiskLevels.Low, 1, 1), (none.Level, none.Likelihood, none.Severity));
        Assert.Empty(none.Matched);

        var both = RiskEvaluator.Evaluate(Matrix, new Dictionary<string, string?> { ["applicant.firstVisit"] = "true", ["application.homeAttestation"] = "false" });
        Assert.Equal((RiskLevels.High, 12), (both.Level, both.Score));
        Assert.Equal(2, both.Matched.Count);

        var strict = RiskEvaluator.Evaluate(Matrix with { HighFrom = 13, CriticalFrom = 20 }, new Dictionary<string, string?> { ["applicant.firstVisit"] = "true", ["application.homeAttestation"] = "false" });
        Assert.Equal(RiskLevels.Medium, strict.Level);
    }

    [Fact]
    public void One_payment_converts_at_the_collector_rate_or_not_at_all()
    {
        var tt = new FeeQuote("TTD", [new FeeLineQuote("base", "Fee", 200m), new FeeLineQuote("vnti-service-fee", "Service", 15m, "platform")], 215m);
        var converted = FeeCalculator.Convert(tt, "JMD", new Dictionary<string, decimal> { ["TTD"] = 23m })!;
        Assert.Equal("JMD", converted.Currency);
        Assert.Equal(4945m, converted.Total);
        Assert.Equal(345m, converted.Lines[1].Amount);
        Assert.Same(tt, FeeCalculator.Convert(tt, "TTD", null));
        Assert.Null(FeeCalculator.Convert(tt, "JMD", new Dictionary<string, decimal> { ["BBD"] = 78m }));
        Assert.Null(FeeCalculator.Convert(tt, "JMD", null));
    }

    [Fact]
    public void Documents_merge_by_code_strictest_wins()
    {
        AttachmentRequirement Requirement(string code, bool required, int size, params string[] types) => new(code, LocalText.Of(("en", code)), Required: required, MediaTypes: types, MaxSizeKb: size);
        var jm = new ServiceRef("JM", "JM-VISA");
        var tt = new ServiceRef("TT", "TT-EVISA");
        var merged = SvcAttachments.Merge(
        [
            (jm, Requirement("ticket", false, 2048, "application/pdf", "image/jpeg")),
            (tt, Requirement("ticket", true, 1024, "application/pdf")),
            (jm, Requirement("photo", true, 512, "image/jpeg")),
            (tt, Requirement("photo", true, 512, "image/png")),
        ]);

        var ticket = Assert.Single(merged, m => m.Code == "ticket");
        Assert.True(ticket is { Required: true, MaxSizeKb: 1024, Shared: true });
        Assert.Equal(["application/pdf"], ticket.MediaTypes);
        Assert.Equal(2, ticket.Services.Count);

        // No format both accept: each service keeps its own upload.
        Assert.Equal(2, merged.Count(m => m.Code == "photo"));
        Assert.All(merged.Where(m => m.Code == "photo"), m => Assert.False(m.Shared));
    }
}
