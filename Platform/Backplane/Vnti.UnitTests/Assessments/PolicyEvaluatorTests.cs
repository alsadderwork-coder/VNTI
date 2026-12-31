using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Assessments;
using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Messaging;

namespace Vnti.UnitTests.Assessments;

public sealed class PolicyEvaluatorTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);

    internal static SubmissionPackageV1 Package(params EvidenceSummary[] evidence) => new(
        Guid.NewGuid(), Guid.NewGuid(), "sub-1", "P", 1, false,
        new ApplicantData("A", "B", new DateOnly(1990, 1, 1), "JOR"),
        new DocumentData("P", "JOR", "X1", new DateOnly(2034, 1, 1), "Verified"),
        evidence, new Dictionary<string, string>(), Guid.NewGuid(), []);

    private static FindingOutcome Evaluate(RuleDefinition rule, SubmissionPackageV1 package) =>
        PolicyEvaluator.Evaluate([rule], new AssessmentInput(package, [], 90, Now))[0].Outcome;

    [Fact]
    public void Injection_detection_not_checked_is_unknown_not_clear()
    {
        var rule = new RuleDefinition("inj", AssessmentDimension.Biometric, RuleKinds.EvidencePassed, Evidence: "InjectionDetection");
        Assert.Equal(FindingOutcome.Unknown, Evaluate(rule, Package(new EvidenceSummary("InjectionDetection", "NotChecked", null, "p", Now))));
    }

    [Fact]
    public void Suspected_spoof_goes_to_review_not_refusal()
    {
        var rule = new RuleDefinition("live", AssessmentDimension.Biometric, RuleKinds.EvidencePassed, Evidence: "Liveness");
        Assert.Equal(FindingOutcome.ReviewRequired, Evaluate(rule, Package(new EvidenceSummary("Liveness", "Failed", 0.1m, "p", Now))));
    }

    [Fact]
    public void Low_quality_and_old_evidence_need_review()
    {
        var rule = new RuleDefinition("face", AssessmentDimension.Biometric, RuleKinds.EvidencePassed, Evidence: "FaceMatch", MinQuality: 0.5m, MaxAgeDays: 30);
        Assert.Equal(FindingOutcome.ReviewRequired, Evaluate(rule, Package(new EvidenceSummary("FaceMatch", "Passed", 0.97m, "p", Now, Quality: 0.3m))));
        Assert.Equal(FindingOutcome.ReviewRequired, Evaluate(rule, Package(new EvidenceSummary("FaceMatch", "Passed", 0.97m, "p", Now.AddDays(-31), Quality: 0.9m))));
        Assert.Equal(FindingOutcome.Satisfied, Evaluate(rule, Package(new EvidenceSummary("FaceMatch", "Passed", 0.97m, "p", Now.AddDays(-1), Quality: 0.9m))));
    }

    [Fact]
    public void Quality_the_provider_did_not_report_needs_review_and_says_so()
    {
        var rule = new RuleDefinition("face", AssessmentDimension.Biometric, RuleKinds.EvidencePassed, Evidence: "FaceMatch", MinQuality: 0.5m);
        var finding = PolicyEvaluator.Evaluate([rule], new AssessmentInput(Package(new EvidenceSummary("FaceMatch", "Passed", 0.97m, "p", Now)), [], 90, Now))[0];
        Assert.Equal((FindingOutcome.ReviewRequired, "the provider did not report the FaceMatch capture quality; the rule asks for at least 0.5"), (finding.Outcome, finding.Explanation));
    }

    [Fact]
    public void Provider_outside_accepted_locations_or_assurance_needs_review()
    {
        var rule = new RuleDefinition("prov", AssessmentDimension.Identity, RuleKinds.ProviderAccepted, Values: ["TT"], MinAssurance: 2);
        Assert.Equal(FindingOutcome.Satisfied, Evaluate(rule, Package(new EvidenceSummary("Liveness", "Passed", 0.9m, "p", Now, ProcessingLocation: "TT", AssuranceLevel: 2))));
        Assert.Equal(FindingOutcome.ReviewRequired, Evaluate(rule, Package(new EvidenceSummary("Liveness", "Passed", 0.9m, "p", Now, ProcessingLocation: "EU", AssuranceLevel: 2))));
        Assert.Equal(FindingOutcome.ReviewRequired, Evaluate(rule, Package(new EvidenceSummary("Liveness", "Passed", 0.9m, "p", Now, ProcessingLocation: "TT", AssuranceLevel: 1))));
    }
}
