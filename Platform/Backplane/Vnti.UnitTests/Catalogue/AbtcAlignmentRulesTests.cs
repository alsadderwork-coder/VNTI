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
        using var file = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "SeedData", "JM.json")));
        return ProductDefinition.Parse(file.RootElement.GetProperty("definition").GetRawText());
    }

    [Fact]
    public void Home_attestation_mode_must_be_known_and_the_activity_needs_it()
    {
        var seed = Seed();
        Assert.Empty(seed.Validate());
        Assert.Contains((seed with { HomeAttestation = "sometimes" }).Validate(), p => p.Contains("homeAttestation must be", StringComparison.Ordinal));

        var steps = seed.Workflow.Steps.ToList();
        steps.Insert(0, new WorkflowStep("home", StepTypes.Activity, steps[0].Id, Activity: WorkflowActivities.HomeAttestation));
        var withActivity = seed with { Workflow = seed.Workflow with { Steps = steps }, HomeAttestation = null };
        Assert.Contains(withActivity.Validate(), p => p.Contains("needs homeAttestation accepted or required", StringComparison.Ordinal));
        Assert.Empty((withActivity with { HomeAttestation = HomeAttestationModes.Accepted }).Validate());
        Assert.Empty((withActivity with { HomeAttestation = HomeAttestationModes.Required }).Validate());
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
        var publication = (Seed() with { Benefits = new ProductBenefits(FastTrackLanes: true), HomeAttestation = HomeAttestationModes.Accepted }).ToPublication();
        Assert.True(publication.Benefits!.FastTrackLanes);
        Assert.Equal(HomeAttestationModes.Accepted, publication.HomeAttestation);
    }

    [Fact]
    public void Attestation_digest_binds_the_passport_and_date_of_birth()
    {
        var id = Guid.Parse("0192d1a0-0000-7000-8000-000000000001");
        var dob = new DateOnly(1991, 3, 3);
        var digest = HomeAttestationBody.Digest(id, "jam", " a1234567 ", dob);
        Assert.Equal(digest, HomeAttestationBody.Digest(id, "JAM", "A1234567", dob));
        Assert.NotEqual(digest, HomeAttestationBody.Digest(id, "JAM", "A1234568", dob));
        Assert.NotEqual(digest, HomeAttestationBody.Digest(id, "JAM", "A1234567", dob.AddDays(1)));
        Assert.NotEqual(digest, HomeAttestationBody.Digest(Guid.CreateVersion7(), "JAM", "A1234567", dob));
        Assert.Equal(64, digest.Length);
    }

    [Fact]
    public void Country_programme_settings_are_checked_at_start()
    {
        Assert.Empty(new CountryProgramme().Validate());
        Assert.True(new CountryProgramme().TakesApplications);
        Assert.False(new CountryProgramme { Participation = ParticipationTiers.LanesOnly }.TakesApplications);
        Assert.NotEmpty(new CountryProgramme { Participation = "partial" }.Validate());
        Assert.NotEmpty(new CountryProgramme { HomeAttestation = true }.Validate());
        Assert.NotEmpty(new CountryProgramme { HomeAttestation = true, NationalityCode = "jm" }.Validate());
        Assert.Empty(new CountryProgramme { HomeAttestation = true, NationalityCode = "JAM" }.Validate());
        Assert.NotEmpty(new CountryProgramme { HomeAttestationMaxDays = 4000 }.Validate());
    }
}
