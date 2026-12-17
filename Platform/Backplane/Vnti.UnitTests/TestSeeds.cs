using Vnti.Infra.Services.Seeding;

namespace Vnti.UnitTests;

/// <summary>The latest country pack seed file of a country (ADR-050), as copied next to the tests.</summary>
internal static class TestSeeds
{
    public static string Pack(string country) => SeedFiles.CountryPacks(SeedFiles.Folder, country)[^1].Path;

    /// <summary>ADR-053: the products of a country the demo no longer seeds, or null when it has none.</summary>
    public static string? Examples(string country)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Data", "Examples", $"{country}.ExtraProducts.json");
        return File.Exists(path) ? path : null;
    }
}
