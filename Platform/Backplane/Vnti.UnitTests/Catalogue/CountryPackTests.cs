using System.Text.Json;
using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Messaging;
using Vnti.Core.Services.Notifications;
using Vnti.Infra.Services.Settings;

namespace Vnti.UnitTests.Catalogue;

/// <summary>ADR-042: every product and template of the country seed packs can be published as written.</summary>
public sealed class CountryPackTests
{
    public static TheoryData<string> Countries => ["JM", "TT", "BB", "GY", "BS", "HT", "SR", "BZ"];

    private static JsonElement Pack(string country)
    {
        using var file = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "SeedData", $"{country}.json")));
        return file.RootElement.GetProperty("pack").Clone();
    }

    [Theory]
    [MemberData(nameof(Countries))]
    public void Pack_products_validate_and_publish(string country)
    {
        var products = Pack(country).GetProperty("products").EnumerateArray().ToList();
        Assert.NotEmpty(products);
        foreach (var product in products)
        {
            var code = product.GetProperty("productCode").GetString()!;
            Assert.StartsWith($"{country}-", code, StringComparison.Ordinal);
            var definition = ProductDefinition.Parse(product.GetProperty("definition").GetRawText());
            Assert.Empty(definition.Validate().Select(p => $"{code}: {p}"));
            Assert.Empty(definition.ToPublication().ContentProblems().Select(p => $"{code}: {p}"));
            if (definition.Kind == ProductKinds.HomeApproval)
            {
                continue;
            }

            Assert.NotEmpty(definition.Lookups!["ports"]);
            Assert.Contains(definition.Questions, q => q is { Id: "portOfEntry", Kind: QuestionDefinition.Choice });
        }
    }

    [Theory]
    [MemberData(nameof(Countries))]
    public void Pack_has_a_home_approval_and_settings_that_validate(string country)
    {
        var pack = Pack(country);
        var home = pack.GetProperty("products").EnumerateArray().Single(p => p.GetProperty("productCode").GetString() == $"{country}-HOME-APPROVAL");
        var definition = ProductDefinition.Parse(home.GetProperty("definition").GetRawText());
        Assert.Equal(ProductKinds.HomeApproval, definition.Kind);
        Assert.Contains(definition.Workflow.Steps, s => s is { Type: StepTypes.Activity, Activity: WorkflowActivities.RiskAssessment });

        var settings = pack.GetProperty("settings").Deserialize<CountrySettingsInput>(SvcCountrySettings.Json)!;
        Assert.Empty(SvcCountrySettings.Problems(settings.Body));
        Assert.NotEmpty(settings.Body.Risk!.All);
        Assert.Equal(country != "BB", settings.Body.Applications!.AcceptNonMemberNationals);
    }

    [Fact]
    public void Trinidad_runs_its_own_workflow_for_Jamaican_citizens()
    {
        using var file = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "SeedData", "TT.json")));
        var definition = ProductDefinition.Parse(file.RootElement.GetProperty("definition").GetRawText());
        Assert.Empty(definition.Validate());
        Assert.Equal("Jamaican citizens", definition.VariantFor("JAM"));
        Assert.Null(definition.VariantFor("HTI"));
        Assert.Contains(definition.WorkflowFor("Jamaican citizens").Steps, s => s.Activity == WorkflowActivities.RiskAssessment);
        Assert.DoesNotContain(definition.WorkflowFor(null).Steps, s => s.Activity == WorkflowActivities.RiskAssessment);
    }

    [Theory]
    [MemberData(nameof(Countries))]
    public void Pack_templates_validate(string country)
    {
        foreach (var notice in Pack(country).GetProperty("notifications").EnumerateArray())
        {
            NotificationTemplateRules.Validate(notice.GetProperty("eventKey").GetString()!, notice.GetProperty("language").GetString()!, notice.GetProperty("channel").GetString()!,
                notice.GetProperty("subject").GetString()!, notice.GetProperty("body").GetString()!);
        }
    }

    [Fact]
    public void Haitian_visa_products_name_the_nationality_and_use_the_national_register()
    {
        var visa = Pack("JM").GetProperty("products").EnumerateArray().First(p => p.GetProperty("productCode").GetString() == "JM-VISA-PTA");
        var definition = ProductDefinition.Parse(visa.GetProperty("definition").GetRawText());
        Assert.Contains(definition.Rules, r => r.Kind == RuleKinds.NationalityIn && r.Values!.Contains("HTI"));
        Assert.Contains(definition.Workflow.Steps, s => s.Type == StepTypes.Http && s.Http!.Connection == "national-register");
        Assert.Contains(definition.Workflow.Steps, s => s.Type == StepTypes.Branch && s.Cases is { Count: > 0 });
        Assert.Contains(definition.Workflow.Steps, s => s.Type == StepTypes.Parallel);
        Assert.Contains("fr", definition.Content!.Summary!.Keys);
        Assert.Contains("ht", definition.Content.Summary.Keys);
    }
}
