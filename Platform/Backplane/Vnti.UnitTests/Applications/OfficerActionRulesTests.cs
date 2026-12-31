using System.Globalization;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Core.Services.Applications;
using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Common;
using Vnti.Core.Services.Security;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Settings;

namespace Vnti.UnitTests.Applications;

/// <summary>ADR-092 to ADR-095: grant reason, checks again, rules after an approval, fines, arrival days, kinds of cases.</summary>
public sealed class OfficerActionRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 30, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid Case = Guid.CreateVersion7();

    private static ExternalCheck Check(string kind, string result, CheckStatus status = CheckStatus.Completed, int minutes = 0) =>
        ExternalCheck.Create(Guid.CreateVersion7(), Case, kind, status, "test", null, result, null, Now.AddMinutes(minutes));

    private static AssessmentFinding Finding(int round, FindingOutcome outcome) =>
        AssessmentFinding.Create(Guid.CreateVersion7(), Case, round, AssessmentDimension.Identity, "rule", outcome, "test", null, 1, Now);

    private static string? Reason(IReadOnlyCollection<ExternalCheck> checks, IReadOnlyCollection<AssessmentFinding>? findings = null, IReadOnlyCollection<ScreeningHit>? hits = null, CaseHandlingSettings? handling = null) =>
        GrantReasons.Preselected(handling ?? new CaseHandlingSettings(), checks, findings ?? [], hits ?? []);

    [Fact]
    public void Grant_opens_with_all_requirements_met_only_for_a_case_with_nothing_against_it()
    {
        Assert.Equal("criteria-met", Reason([Check("civilRegister", ActivityResults.Passed)], [Finding(1, FindingOutcome.Satisfied)]));
        Assert.Null(Reason([Check("civilRegister", ActivityResults.Failed)]));
        Assert.Null(Reason([Check("civilRegister", "unavailable", CheckStatus.Unavailable)]));
        Assert.Null(Reason([], [Finding(1, FindingOutcome.ReviewRequired)]));

        // Only the latest result of a check and the latest round of findings count.
        Assert.Equal("criteria-met", Reason([Check("civilRegister", ActivityResults.Failed), Check("civilRegister", ActivityResults.Passed, minutes: 5)], [Finding(1, FindingOutcome.NotSatisfied), Finding(2, FindingOutcome.Satisfied)]));
        Assert.Null(Reason([Check("civilRegister", ActivityResults.Passed), Check("civilRegister", ActivityResults.Failed, minutes: 5)]));

        Assert.Null(Reason([], handling: new CaseHandlingSettings(PreselectGrantReason: false)));
        var own = new DecisionReason("own-reason", DecisionReason.Grant, DecisionReason.Defaults[0].Label);
        Assert.Equal("own-reason", Reason([], handling: new CaseHandlingSettings(DecisionReasons: [own])));
    }

    [Fact]
    public void A_screening_hit_blocks_the_reason_until_it_was_cleared()
    {
        var hit = ScreeningHit.Create(Guid.CreateVersion7(), Case, Guid.CreateVersion7(), "list", "national", "1", "name", 0.9m, "name", "sig", Now);
        var screening = Check(CheckKinds.Screening, "possible-match");
        Assert.Null(Reason([screening], hits: [hit]));
        hit.Status = ScreeningHitStatus.FalsePositive;
        Assert.Equal("criteria-met", Reason([screening], hits: [hit]));
    }

    [Fact]
    public void The_checks_start_again_at_the_first_check_and_ask_the_traveller_nothing()
    {
        var workflow = new WorkflowDefinition(
        [
            new WorkflowStep("pay", StepTypes.Activity, Next: "identity") { Activity = WorkflowActivities.Payment },
            new WorkflowStep("identity", StepTypes.Activity, Next: "assess") { Activity = WorkflowActivities.ConsultIssuer },
            new WorkflowStep("assess", StepTypes.Policy, Next: "officer"),
            new WorkflowStep("officer", StepTypes.HumanTask, Next: "end"),
            new WorkflowStep("end", StepTypes.End),
        ]);
        Assert.True(WorkflowRerun.Skips(WorkflowActivities.Payment));
        Assert.False(WorkflowRerun.CanStartAt(workflow, "pay"));
        Assert.Equal("identity", WorkflowRerun.StartStep(workflow, []));
        Assert.Equal("officer", WorkflowRerun.OfficerStep(workflow).Id);

        // The designer's mark wins over the first check on the path.
        var marked = new WorkflowDefinition([.. workflow.Steps.Select(s => s.Id == "assess" ? s with { FirstCheck = true } : s)]);
        Assert.Equal("assess", WorkflowRerun.StartStep(marked, ["identity"]));
    }

    [Fact]
    public void After_an_approval_an_officer_suspends_and_a_supervisor_decides_the_rest_by_default()
    {
        var rules = new AfterApprovalSettings();
        Assert.Equal(AfterApprovalSettings.AtOnce, rules.For(StatusReason.Suspend, supervisor: false));
        Assert.Equal(AfterApprovalSettings.NotAllowed, rules.For(StatusReason.Reinstate, supervisor: false));
        Assert.Equal(AfterApprovalSettings.NeedsApproval, rules.For(StatusReason.Revoke, supervisor: false));
        Assert.All(new[] { StatusReason.Suspend, StatusReason.Reinstate, StatusReason.Revoke }, a => Assert.Equal(AfterApprovalSettings.AtOnce, rules.For(a, supervisor: true)));
        Assert.Empty(rules.Problems());
        Assert.NotEmpty((rules with { SupervisorRevoke = AfterApprovalSettings.NotAllowed }).Problems()); // nobody could revoke
        Assert.NotEmpty((rules with { OfficerRevoke = "sometimes" }).Problems());
    }

    [Fact]
    public void A_claim_keeps_the_hours_a_country_chose_and_the_old_default_becomes_thirty_minutes()
    {
        Assert.Equal(30, new CaseHandlingSettings().ClaimReleaseMinutes);
        Assert.Equal(120, new CaseHandlingSettings(ClaimIdleHours: 2).ClaimReleaseMinutes);
        Assert.Equal(0, new CaseHandlingSettings(ClaimIdleHours: null).ClaimReleaseMinutes);
        Assert.Equal(45, new CaseHandlingSettings(ClaimIdleMinutes: 45).ClaimReleaseMinutes);
    }

    [Theory]
    [InlineData("false", "none")]
    [InlineData("true", "unpaid")]
    [InlineData("maybe", "not-checked")]
    [InlineData(null, "not-checked")]
    public void Only_a_clear_answer_says_whether_there_are_fines(string? unpaid, string result)
    {
        var outputs = new Dictionary<string, string> { ["amount"] = "120.50", ["currency"] = "JOD" };
        if (unpaid is not null)
        {
            outputs["unpaid"] = unpaid;
        }

        var answer = Fines.Read(outputs);
        Assert.Equal(result, answer.Result);
        Assert.Equal(result == Fines.Unpaid ? 120.50m : null, answer.Amount);
    }

    [Fact]
    public void Trips_are_listed_by_arrival_day_from_today_to_a_month_ahead()
    {
        var today = new DateOnly(2026, 12, 30);
        Assert.Equal((today, new DateOnly(2027, 1, 30)), DateRange.Arrivals(null, null, today));
        Assert.Equal((new DateOnly(2026, 11, 1), new DateOnly(2027, 6, 1)), DateRange.Arrivals("2026-11-01", "2027-06-01", today));
        string Code(string? from, string? to) => Assert.Throws<ServiceProblemException>(() => DateRange.Arrivals(from, to, today)).Code;
        Assert.Equal("date-range-incomplete", Code("2026-12-30", null));
        Assert.Equal("date-range-reversed", Code("2027-01-02", "2027-01-01"));
        Assert.Equal("date-range-too-long", Code("2026-01-01", "2027-06-01"));
    }

    [Fact]
    public void Citizens_and_foreign_applicants_have_their_own_permissions()
    {
        var access = new CaseAccess(new Vnti.Infra.Settings.NodeSettings(Vnti.Core.Domain.Common.CountryCode.Parse("JO"), new Uri("https://jo.test"), new Uri("https://jo.test/return"), "synthetic"));
        Assert.True(access.SeesAll); // work without a person is not limited
        access.LimitTo(p => p is Permissions.ApplicationsRead or Permissions.CitizensRead or Permissions.CitizensDecide);
        Assert.True(access.MayDecide("JOR"));
        Assert.False(access.MayDecide("GBR"));
        Assert.Equal([CaseKinds.Citizens], access.Decidable());
        Assert.Equal(ProblemKind.Forbidden, Assert.Throws<ServiceProblemException>(() => access.Require("GBR", decide: true)).Kind);

        access.LimitTo(p => p == Permissions.CitizensRead);
        Assert.False(access.SeesAll);
        Assert.Equal(ProblemKind.NotFound, Assert.Throws<ServiceProblemException>(() => access.Require("GBR")).Kind);
        access.Require("JOR");
    }

    [Fact]
    public void An_address_that_tries_unknown_accounts_is_stopped_and_others_are_not()
    {
        using var limit = new Vnti.Di.UnknownAddressLimit(5);
        for (var i = 0; i < 5; i++)
        {
            Assert.False(limit.Reached("198.51.100.1"), i.ToString(CultureInfo.InvariantCulture));
            limit.Count("198.51.100.1");
        }

        Assert.True(limit.Reached("198.51.100.1"));
        Assert.False(limit.Reached("198.51.100.2"));
    }
}
