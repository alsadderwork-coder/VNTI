using System.Text.Json;
using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Messaging;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Assessments;
using Vnti.Infra.Services.Authorisations;
using Vnti.Infra.Services.Catalogue;
using Vnti.Infra.Services.Exchange;
using Vnti.Infra.Services.Integrations;
using Vnti.Infra.Services.Movement;
using Vnti.Infra.Services.Notifications;
using Vnti.Infra.Services.Payments;
using Vnti.Infra.Services.Reporting;
using Vnti.Infra.Services.Scheduling;
using Vnti.Infra.Services.Trips;
using Vnti.Infra.Services.Wallet;
using Vnti.Infra.Settings;

namespace Vnti.UnitTests.Catalogue;

/// <summary>ADR-028: product and programme rules for home attestation, employer and participation tiers.</summary>
public sealed class AbtcAlignmentRulesTests
{
    private static ProductDefinition Seed()
    {
        using var file = JsonDocument.Parse(File.ReadAllText(TestSeeds.Pack("JM")));
        return ProductDefinition.Parse(file.RootElement.GetProperty("definition").GetRawText());
    }

    [Fact]
    public void First_approval_mode_must_be_known_and_the_removed_attestation_activity_is_refused()
    {
        var seed = Seed();
        Assert.Empty(seed.Validate());
        Assert.Contains((seed with { FirstApproval = "sometimes" }).Validate(), p => p.Contains("firstApproval must be", StringComparison.Ordinal));
        Assert.Empty((seed with { FirstApproval = FirstApprovalModes.Required }).Validate());

        // OP item 25: the home-country attestation activity no longer exists for new versions.
        var steps = seed.Workflow.Steps.ToList();
        steps.Insert(0, new WorkflowStep("home", StepTypes.Activity, steps[0].Id, Activity: "homeAttestation"));
        Assert.NotEmpty((seed with { Workflow = seed.Workflow with { Steps = steps } }).Validate());
    }

    [Fact]
    public void Employer_can_be_required_only_when_it_is_asked_for()
    {
        var seed = Seed();
        Assert.Contains((seed with { Identity = new IdentityRequirements(EmployerRequired: true) }).Validate(), p => p.Contains("employerRequired", StringComparison.Ordinal));
        Assert.Empty((seed with { Identity = new IdentityRequirements(Employer: true, EmployerRequired: true) }).Validate());
    }

    [Fact]
    public void Benefits_reach_the_publication()
    {
        var publication = (Seed() with { Benefits = new ProductBenefits(FastTrackLanes: true), FirstApproval = FirstApprovalModes.Accepted }).ToPublication();
        Assert.True(publication.Benefits!.FastTrackLanes);
        Assert.Equal(FirstApprovalModes.Accepted, publication.FirstApproval);
    }

    [Fact]
    public void Country_programme_settings_are_checked_at_start()
    {
        Assert.Empty(new CountryProgramme().Validate());
        Assert.True(new CountryProgramme().TakesApplications);
        Assert.False(new CountryProgramme { Participation = ParticipationTiers.LanesOnly }.TakesApplications);
        Assert.NotEmpty(new CountryProgramme { Participation = "partial" }.Validate());
        Assert.Empty(new CountryProgramme { NationalityCode = "JAM" }.Validate());
    }
}
