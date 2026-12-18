using System.Text.Json;
using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Identity;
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

/// <summary>ADR-033: product, programme and legal-basis rules for R1 to R5.</summary>
public sealed class MarketEntryRulesTests
{
    private static ProductDefinition Seed()
    {
        using var file = JsonDocument.Parse(File.ReadAllText(TestSeeds.Pack("JM")));
        return ProductDefinition.Parse(file.RootElement.GetProperty("definition").GetRawText());
    }

    [Fact]
    public void Identity_card_is_a_travel_document_and_products_name_only_travel_documents()
    {
        Assert.True(DocumentTypes.IsTravelDocument("P"));
        Assert.True(DocumentTypes.IsTravelDocument("ID"));
        Assert.False(DocumentTypes.IsTravelDocument("RP"));

        var seed = Seed();
        Assert.Equal(["P"], seed.ToPublication().AcceptedTravelDocuments);
        Assert.Empty((seed with { TravelDocuments = ["P", "ID"] }).Validate());
        Assert.Equal(["P", "ID"], (seed with { TravelDocuments = ["P", "ID"] }).ToPublication().AcceptedTravelDocuments);
        Assert.Contains((seed with { TravelDocuments = ["RP"] }).Validate(), p => p.Contains("'RP' is not a travel document", StringComparison.Ordinal));
        Assert.Contains((seed with { TravelDocuments = [] }).Validate(), p => p.Contains("at least one", StringComparison.Ordinal));
        Assert.Contains((seed with { TravelDocuments = ["P", "P"] }).Validate(), p => p.Contains("each once", StringComparison.Ordinal));
    }

    [Fact]
    public void National_link_and_kind_are_closed_values_and_a_lane_enrolment_has_lanes_and_no_link()
    {
        var seed = Seed();
        Assert.Empty((seed with { NationalAuthorisation = NationalAuthorisationModes.Linked }).Validate());
        Assert.True((seed with { NationalAuthorisation = NationalAuthorisationModes.Linked }).ToPublication().IsNationallyLinked);
        Assert.Contains((seed with { NationalAuthorisation = "maybe" }).Validate(), p => p.Contains("nationalAuthorisation must be", StringComparison.Ordinal));
        Assert.Contains((seed with { Kind = "visa" }).Validate(), p => p.Contains("kind must be", StringComparison.Ordinal));

        var lanes = seed with { Kind = ProductKinds.LaneEnrolment, Benefits = new ProductBenefits(FastTrackLanes: true) };
        Assert.Empty(lanes.Validate());
        Assert.True(lanes.ToPublication().IsLaneEnrolment);
        Assert.Contains((lanes with { Benefits = null }).Validate(), p => p.Contains("needs benefits.fastTrackLanes", StringComparison.Ordinal));
        Assert.Contains((lanes with { NationalAuthorisation = NationalAuthorisationModes.Linked }).Validate(), p => p.Contains("cannot be linked", StringComparison.Ordinal));
    }

    [Fact]
    public void Lane_recognition_lists_member_codes()
    {
        Assert.Empty(new CountryProgramme { LaneRecognition = ["JM", "bb"] }.Validate());
        Assert.True(new CountryProgramme { LaneRecognition = ["JM", "bb"] }.RecognisesLanesOf("BB"));
        Assert.False(new CountryProgramme { LaneRecognition = ["JM"] }.RecognisesLanesOf("TT"));
        Assert.NotEmpty(new CountryProgramme { LaneRecognition = ["JAM"] }.Validate());
    }

    [Fact]
    public void Legal_basis_register_lists_what_blocks_go_live()
    {
        var empty = new LegalBasisRegister();
        Assert.Equal(["no enrolment instrument", "no retention instrument", "no cross-border transfer instrument", "no data exchange instrument with TT"], empty.GoLiveProblems(["TT"]));

        var register = new LegalBasisRegister
        {
            Enrolment = "Synthetic Act s.1",
            Retention = "Synthetic Act s.2",
            CrossBorderTransfer = "Synthetic Act s.3",
            Exchange = new() { ["tt"] = "Synthetic JM-TT arrangement", ["BB"] = " " },
        };
        Assert.True(register.HasExchangeWith("TT"));
        Assert.False(register.HasExchangeWith("BB"));
        Assert.Equal(["no data exchange instrument with BB"], register.GoLiveProblems(["TT", "BB"]));
        Assert.Empty(register.GoLiveProblems(["TT"]));
    }
}

/// <summary>ADR-033 D1: every demo country's seed product is valid and uses the country's currency.</summary>
public sealed class DemoCountrySeedTests
{
    [Theory]
    [InlineData("JM", "JMD")]
    [InlineData("TT", "TTD")]
    [InlineData("BB", "BBD")]
    [InlineData("GY", "GYD")]
    [InlineData("BS", "BSD")]
    [InlineData("HT", "HTG")]
    [InlineData("SR", "SRD")]
    [InlineData("BZ", "BZD")]
    [InlineData("JO", "JOD")]
    [InlineData("KE", "KES")]
    [InlineData("RW", "RWF")]
    [InlineData("UG", "UGX")]
    [InlineData("GH", "GHS")]
    [InlineData("NG", "NGN")]
    [InlineData("SN", "XOF")]
    [InlineData("CI", "XOF")]
    [InlineData("AO", "AOA")]
    [InlineData("ZM", "ZMW")]
    [InlineData("ZA", "ZAR")]
    public void Seed_product_is_valid(string country, string currency)
    {
        using var file = JsonDocument.Parse(File.ReadAllText(TestSeeds.Pack(country)));
        var definition = ProductDefinition.Parse(file.RootElement.GetProperty("definition").GetRawText());
        Assert.Empty(definition.Validate());
        Assert.Equal(currency, definition.Currency);
        Assert.StartsWith($"{country}-", file.RootElement.GetProperty("productCode").GetString(), StringComparison.Ordinal);
        Assert.False(definition.ToPublication().IsLaneEnrolment); // ADR-053: every member, Barbados too, offers the pre-clearance.
    }

    [Fact]
    public void Demo_countries_have_a_platform_fee_in_their_currency_and_a_business_project()
    {
        Assert.Equal(["JM", "TT", "BB", "GY", "BS", "HT", "SR", "BZ", "JO"], Vnti.Admin.DevSetup.DemoCountries.DefaultCodes);
        Assert.Equal(19, Vnti.Admin.DevSetup.DemoCountries.AllCodes.Count);
        foreach (var country in Vnti.Admin.DevSetup.DemoCountries.All)
        {
            Assert.Equal(country.Currency, Vnti.Admin.DevSetup.DemoCountries.PlatformFees[country.Code].Currency);
            // Project name: the country name without accents, spaces or apostrophes, each word capitalised (Côte d'Ivoire -> CoteDIvoire).
            var plain = country.Name.Replace("ô", "o", StringComparison.Ordinal); // tests run with invariant globalization, so no Unicode normalisation
            var host = "Vnti.Business." + string.Concat(plain.Split(' ', '\'').Where(w => w.Length > 0).Select(w => char.ToUpperInvariant(w[0]) + w[1..]));
            Assert.True(File.Exists(Path.Combine(RepositoryRoot(), "Platform", "Business", host, host + ".csproj")), host);
        }
    }

    private static string RepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Vnti.slnx")) && !Directory.Exists(Path.Combine(dir.FullName, "Platform", "Business")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}
