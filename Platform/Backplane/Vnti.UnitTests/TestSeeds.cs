using System.Text.Json;
using Vnti.Core.Services.Catalogue;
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
}
