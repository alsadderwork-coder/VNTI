using Vnti.Infra.Services.Seeding;

namespace Vnti.UnitTests;

/// <summary>The latest country pack seed file of a country (ADR-050), as copied next to the tests.</summary>
internal static class TestSeeds
{
    public static string Pack(string country) => SeedFiles.CountryPacks(SeedFiles.Folder, country)[^1].Path;
}
