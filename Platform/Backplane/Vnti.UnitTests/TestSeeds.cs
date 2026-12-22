using System.Text.Json;
using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Messaging;
using Vnti.Infra.Services.Seeding;

namespace Vnti.UnitTests;

/// <summary>The latest country pack seed file of a country (ADR-050), as copied next to the tests.</summary>
internal static class TestSeeds
{
    public static string Pack(string country) => SeedFiles.CountryPacks(SeedFiles.Folder, country)[^1].Path;

    /// <summary>The reusable blocks of a country's seed file, by code (all seeded as version 1).</summary>
    public static Func<string, int, IReadOnlyList<WorkflowStep>?> Blocks(string country)
    {
        using var file = JsonDocument.Parse(File.ReadAllText(Pack(country)));
        var blocks = file.RootElement.TryGetProperty("blocks", out var seeded)
            ? seeded.EnumerateArray().ToDictionary(b => b.GetProperty("code").GetString()!, b => (IReadOnlyList<WorkflowStep>)b.GetProperty("steps").Deserialize<List<WorkflowStep>>(ProductDefinition.JsonOptions)!)
            : [];
        return (code, version) => version == 1 && blocks.TryGetValue(code, out var steps) ? steps : null;
    }

    /// <summary>A seeded definition with its block steps replaced by the blocks' steps, as submission does.</summary>
    public static ProductDefinition Expanded(ProductDefinition design, string country)
    {
        var resolve = Blocks(country);
        WorkflowDefinition Expand(WorkflowDefinition workflow)
        {
            var (expanded, problems) = WorkflowBlocks.Expand(workflow, resolve);
            return problems.Count == 0 ? expanded : throw new InvalidOperationException(string.Join("; ", problems));
        }

        return design with
        {
            Workflow = Expand(design.Workflow),
            NationalityWorkflows = design.NationalityWorkflows?.Select(v => v with { Workflow = Expand(v.Workflow) }).ToList(),
        };
    }

    /// <summary>ADR-053: the products of a country the demo no longer seeds, or null when it has none.</summary>
    public static string? Examples(string country)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Data", "Examples", $"{country}.ExtraProducts.json");
        return File.Exists(path) ? path : null;
    }

    /// <summary>
    /// ADR-074 made the seeded destination services free (the one fee is paid at home). Tests of fee, expedite and
    /// payment rules use this: the seed with the paid lines it had before (JM: JMD 300 + 150 expedited).
    /// </summary>
    public static ProductDefinition Paid(ProductDefinition seed) => seed with
    {
        PaymentRequired = null,
        ExpediteAvailable = true,
        Fees = JsonSerializer.Deserialize<List<FeeLineDefinition>>("""
            [
              { "code": "base", "label": "Authorisation fee", "amount": 300, "appliesWhen": "always", "recipient": "government", "accountCode": "JM-GOV-VISA-01",
                "description": { "en": "Covers assessment of one application by the destination." }, "labels": { "ar": "رسوم التصريح" } },
              { "code": "expedite", "label": "Expedited processing", "amount": 150, "appliesWhen": "expedited", "recipient": "government", "accountCode": "JM-GOV-EXP-01",
                "description": { "en": "Decision within the expedited target instead of the standard one." }, "labels": { "ar": "المعالجة المستعجلة" } }
            ]
            """, ProductDefinition.JsonOptions)!,
    };

    /// <summary>
    /// ADR-074 as amended (22 December 2026): a destination service with application fees, a payment switch or a payment
    /// step is refused at publication. The fee rules are still those of the home approval, so tests of them keep the
    /// destination shape of <see cref="Paid"/>; this asserts that the only problem is that refusal.
    /// </summary>
    public static void AssertValidButForApplicationFees(ProductDefinition definition)
    {
        var problems = definition.Validate();
        var charges = definition.Kind != ProductKinds.HomeApproval && (definition.Fees.Count > 0 || definition.PaymentRequired == true || definition.FeeDue == FeeDueStages.Workflow);
        if (charges)
        {
            Assert.Equal(["a destination service charges nothing at application: remove its fees and sell entry types at trip time"], problems);
        }
        else
        {
            Assert.Empty(problems);
        }
    }
}
