using Vnti.Infra.Services.Seeding;

namespace Vnti.UnitTests.Seeding;

/// <summary>ADR-050: seed files in Vnti.Admin/Data/Seeds follow AMAN's dated naming and are tracked by checksum.</summary>
public sealed class SeedFilesTests
{
    [Fact]
    public void Every_seed_file_is_well_named_and_each_demo_country_has_one_pack()
    {
        Assert.Empty(SeedFiles.BadlyNamed(SeedFiles.Folder));
        foreach (var country in Vnti.Admin.DevSetup.DemoCountries.AllCodes)
        {
            Assert.Single(SeedFiles.CountryPacks(SeedFiles.Folder, country));
        }
    }

    [Fact]
    public void Name_gives_country_stamp_and_type()
    {
        var file = SeedFiles.Parse(Path.Combine("x", "JO-202612171100.CountryPack.json"));
        Assert.NotNull(file);
        Assert.Equal("JO", file.Name);
        Assert.Equal(SeedFiles.CountryPack, file.Type);
        Assert.Equal(new DateTime(2026, 12, 17, 11, 0, 0), file.Stamp);
        Assert.Null(SeedFiles.Parse(Path.Combine("x", "JO.json")));
    }

    [Fact]
    public void Checksum_ignores_line_endings_and_byte_order_mark()
    {
        var directory = Directory.CreateTempSubdirectory("vnti-seed-");
        try
        {
            var unix = Path.Combine(directory.FullName, "a.json");
            var windows = Path.Combine(directory.FullName, "b.json");
            File.WriteAllText(unix, "{\n  \"a\": 1\n}\n");
            File.WriteAllBytes(windows, [0xEF, 0xBB, 0xBF, .. System.Text.Encoding.UTF8.GetBytes("{\r\n  \"a\": 1\r\n}\r\n")]);
            Assert.Equal(SeedFiles.Checksum(unix), SeedFiles.Checksum(windows));
            Assert.Matches("^[0-9A-F]{64}$", SeedFiles.Checksum(unix));
            File.WriteAllText(windows, "{\n  \"a\": 2\n}\n");
            Assert.NotEqual(SeedFiles.Checksum(unix), SeedFiles.Checksum(windows));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
