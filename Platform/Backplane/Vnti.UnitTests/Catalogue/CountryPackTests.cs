using System.Text.Json;
using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Messaging;
using Vnti.Core.Services.Notifications;
using Vnti.Infra.Services.Settings;

namespace Vnti.UnitTests.Catalogue;

/// <summary>ADR-042: every product and template of the country seed packs can be published as written.</summary>
public sealed class CountryPackTests
{
    public static TheoryData<string> Countries => ["JM", "TT", "BB", "GY", "BS", "HT", "SR", "BZ", "JO"];

    private static JsonElement Pack(string country)
    {
        using var file = JsonDocument.Parse(File.ReadAllText(TestSeeds.Pack(country)));
        return file.RootElement.GetProperty("pack").Clone();
    }

    private static List<JsonElement> Examples(string country)
    {
        if (TestSeeds.Examples(country) is not { } path)
        {
            return [];
        }

        using var file = JsonDocument.Parse(File.ReadAllText(path));
        return file.RootElement.GetProperty("products").EnumerateArray().Select(p => p.Clone()).ToList();
    }

    [Theory]
    [MemberData(nameof(Countries))]
    public void Every_risk_matrix_a_seeded_workflow_names_is_in_the_pack_and_valid(string country)
    {
        // ADR-069: the pack's matrices are seeded before its products, so every name a risk step uses must be there.
        using var file = JsonDocument.Parse(File.ReadAllText(TestSeeds.Pack(country)));
        var matrices = file.RootElement.GetProperty("riskMatrices").Deserialize<List<Vnti.Infra.Services.Workflow.RiskMatrixInput>>(ProductDefinition.JsonOptions)!;
        Assert.All(matrices, m => Assert.Empty(Vnti.Core.Services.Assessments.RiskMatrices.Problems(m.Code, m.Body)));
        var codes = matrices.Select(m => m.Code).ToHashSet(StringComparer.Ordinal);
        var definitions = new List<ProductDefinition> { ProductDefinition.Parse(file.RootElement.GetProperty("definition").GetRawText()) };
        if (file.RootElement.GetProperty("pack").TryGetProperty("products", out var products))
        {
            definitions.AddRange(products.EnumerateArray().Select(p => ProductDefinition.Parse(p.GetProperty("definition").GetRawText())));
        }

        // The blocks are seeded before the products too; a risk step inside a block counts as the product's.
        var blocks = file.RootElement.GetProperty("blocks").Deserialize<List<Vnti.Infra.Services.Workflow.WorkflowBlockInput>>(ProductDefinition.JsonOptions)!;
        Assert.All(blocks, b => Assert.Empty(WorkflowBlocks.Validate(b.Steps)));
        definitions = definitions.Select(d => TestSeeds.Expanded(d, country)).ToList();
        var named = definitions.SelectMany(d => new[] { d.Workflow }.Concat(d.NationalityWorkflows?.Select(n => n.Workflow) ?? [])).SelectMany(w => w.Steps).Where(s => s.RiskMatrix is not null).Select(s => s.RiskMatrix!).ToList();
        Assert.NotEmpty(named);
        Assert.All(named, code => Assert.Contains(code, codes));
        Assert.All(definitions, d => Assert.Empty(d.Validate()));
    }

    [Theory]
    [MemberData(nameof(Countries))]
    public void Pack_and_example_products_validate_and_publish(string country)
    {
        var products = Pack(country).GetProperty("products").EnumerateArray().Concat(Examples(country)).ToList();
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

            if (definition.Kind == ProductKinds.LaneEnrolment)
            {
                continue;
            }

            Assert.NotEmpty(definition.Lookups!["ports"]);
            Assert.Contains(definition.Questions, q => q is { Id: "portOfEntry", Kind: QuestionDefinition.Choice });
        }
    }

    [Theory]
    [MemberData(nameof(Countries))]
    public void Demo_seeds_one_multiple_entry_pre_clearance_per_country(string country)
    {
        // ADR-053: the seeded destination product is the country's pre-clearance, multiple entry; the pack adds only the home approval.
        using var file = JsonDocument.Parse(File.ReadAllText(TestSeeds.Pack(country)));
        Assert.Equal($"{country}-PRECLEARANCE", file.RootElement.GetProperty("productCode").GetString());
        var definition = ProductDefinition.Parse(file.RootElement.GetProperty("definition").GetRawText());
        Assert.Empty(definition.Validate());
        Assert.Null(definition.MaxEntries);
        Assert.True(definition.Kind is null or ProductKinds.Authorisation, definition.Kind);
        Assert.All(Pack(country).GetProperty("products").EnumerateArray(), p => Assert.Equal($"{country}-HOME-APPROVAL", p.GetProperty("productCode").GetString()));
    }

    [Theory]
    [MemberData(nameof(Countries))]
    public void Pack_has_a_home_approval_and_settings_that_validate(string country)
    {
        var pack = Pack(country);
        var home = pack.GetProperty("products").EnumerateArray().Single(p => p.GetProperty("productCode").GetString() == $"{country}-HOME-APPROVAL");
        var definition = TestSeeds.Expanded(ProductDefinition.Parse(home.GetProperty("definition").GetRawText()), country);
        Assert.Equal(ProductKinds.HomeApproval, definition.Kind);
        Assert.Contains(definition.Workflow.Steps, s => s is { Type: StepTypes.Activity, Activity: WorkflowActivities.RiskAssessment });

        var settings = pack.GetProperty("settings").Deserialize<CountrySettingsInput>(SvcCountrySettings.Json)!;
        Assert.Empty(SvcCountrySettings.Problems(settings.Body));
        Assert.NotEmpty(settings.Body.Risk!.All);
        Assert.Equal(country != "BB", settings.Body.Applications!.AcceptNonMemberNationals);
    }

    [Fact]
    public void Jordan_home_approval_requires_a_bank_statement()
    {
        var home = Pack("JO").GetProperty("products").EnumerateArray().Single(p => p.GetProperty("productCode").GetString() == "JO-HOME-APPROVAL");
        var definition = TestSeeds.Expanded(ProductDefinition.Parse(home.GetProperty("definition").GetRawText()), "JO");
        Assert.Empty(definition.Validate());
        var asked = Assert.Single(definition.Attachments!);
        Assert.Equal("bank-statement", asked.Code);
        Assert.True(asked.Required);
    }

    [Fact]
    public void Trinidad_runs_its_own_workflow_for_Jamaican_citizens()
    {
        using var file = JsonDocument.Parse(File.ReadAllText(TestSeeds.Pack("TT")));
        var design = ProductDefinition.Parse(file.RootElement.GetProperty("definition").GetRawText());
        Assert.Empty(design.Validate());
        var definition = TestSeeds.Expanded(design, "TT");
        Assert.Empty(definition.Validate());
        Assert.Equal("Jamaican citizens", definition.VariantFor("JAM"));
        Assert.Null(definition.VariantFor("HTI"));
        // ADR-069: the Jamaican variant runs the CARICOM matrix; the main workflow chooses CARICOM, NON-MEMBER or STANDARD by nationality.
        Assert.Contains(definition.WorkflowFor("Jamaican citizens").Steps, s => s.Activity == WorkflowActivities.RiskAssessment && s.RiskMatrix == "CARICOM");
        Assert.Equal(["CARICOM", "NON-MEMBER", "STANDARD"], definition.WorkflowFor((string?)null).Steps.Where(s => s.Activity == WorkflowActivities.RiskAssessment).Select(s => s.RiskMatrix!).Order(StringComparer.Ordinal));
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
        var visa = Examples("JM").First(p => p.GetProperty("productCode").GetString() == "JM-VISA-PTA");
        var definition = ProductDefinition.Parse(visa.GetProperty("definition").GetRawText());
        Assert.Contains(definition.Rules, r => r.Kind == RuleKinds.NationalityIn && r.Values!.Contains("HTI"));
        Assert.Contains(definition.Workflow.Steps, s => s.Type == StepTypes.Http && s.Http!.Connection == "national-register");
        Assert.Contains(definition.Workflow.Steps, s => s.Type == StepTypes.Branch && s.Cases is { Count: > 0 });
        Assert.Contains(definition.Workflow.Steps, s => s.Type == StepTypes.Parallel);
        Assert.Contains("fr", definition.Content!.Summary!.Keys);
        Assert.Contains("ht", definition.Content.Summary.Keys);
    }
}
