using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Vnti.Infra.Services.Seeding;

/// <summary>
/// ADR-050, after AMAN's seed files: demo seed data lives in Vnti.Admin/Data/Seeds as
/// <c>&lt;name&gt;-&lt;yyyyMMddHHmm&gt;.&lt;Type&gt;.json</c>. Files of a type apply in stamp order, then by name. Each applied
/// file is recorded with its checksum; a file that changes after it was applied is reported, not applied again.
/// </summary>
public static partial class SeedFiles
{
    /// <summary>A country's demo products, settings and templates (the sample product and its pack).</summary>
    public const string CountryPack = "CountryPack";

    /// <summary>ADR-098: lookups for a country's library (cities), also applied to a stack whose country pack was applied before.</summary>
    public const string Lookups = "Lookups";

    public static readonly IReadOnlyList<string> Types = [CountryPack, Lookups];

    /// <summary>Where the files are copied next to a process that applies them.</summary>
    public static string Folder => Path.Combine(AppContext.BaseDirectory, "Data", "Seeds");

    public sealed record SeedFile(string FileName, string Name, string Type, DateTime Stamp, string Path);

    /// <summary>The well-named files of <paramref name="type"/> in <paramref name="folder"/>, in the order they apply.</summary>
    public static IReadOnlyList<SeedFile> List(string folder, string type)
    {
        if (!Directory.Exists(folder))
        {
            return [];
        }

        return Directory.GetFiles(folder, $"*.{type}.json")
            .Select(path => Parse(path))
            .OfType<SeedFile>()
            .Where(f => f.Type == type)
            .OrderBy(f => f.Stamp)
            .ThenBy(f => f.Name, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>The country pack files of one country: their name is the ISO 3166-1 alpha-2 code.</summary>
    public static IReadOnlyList<SeedFile> CountryPacks(string folder, string country) => Of(folder, CountryPack, country);

    /// <summary>The files of <paramref name="type"/> named after one country.</summary>
    public static IReadOnlyList<SeedFile> Of(string folder, string type, string country) =>
        List(folder, type).Where(f => string.Equals(f.Name, country, StringComparison.OrdinalIgnoreCase)).ToList();

    /// <summary>Files in the folder whose name does not follow the pattern or whose type is unknown; they are never applied.</summary>
    public static IReadOnlyList<string> BadlyNamed(string folder) =>
        !Directory.Exists(folder)
            ? []
            : Directory.GetFiles(folder, "*.json").Where(p => Parse(p) is not { } f || !Types.Contains(f.Type)).Select(System.IO.Path.GetFileName).OfType<string>().ToList();

    public static SeedFile? Parse(string path)
    {
        var fileName = System.IO.Path.GetFileName(path);
        var match = Pattern().Match(fileName);
        if (!match.Success || !DateTime.TryParseExact(match.Groups["stamp"].Value, "yyyyMMddHHmm", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var stamp))
        {
            return null;
        }

        return new SeedFile(fileName, match.Groups["name"].Value, match.Groups["type"].Value, stamp, path);
    }

    /// <summary>
    /// SHA-256 (upper-case hex) of the file with a leading UTF-8 byte order mark dropped and CRLF read as LF, so a
    /// Windows checkout gives the same checksum as the file in git.
    /// </summary>
    public static string Checksum(string path)
    {
        var bytes = File.ReadAllBytes(path);
        var start = bytes.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]) ? 3 : 0;
        var normalized = new List<byte>(bytes.Length - start);
        for (var i = start; i < bytes.Length; i++)
        {
            if (bytes[i] == (byte)'\r' && i + 1 < bytes.Length && bytes[i + 1] == (byte)'\n')
            {
                continue;
            }

            normalized.Add(bytes[i]);
        }

        return Convert.ToHexString(SHA256.HashData(normalized.ToArray()));
    }

    [GeneratedRegex(@"^(?<name>.+)-(?<stamp>\d{12})\.(?<type>[A-Za-z]+)\.json$")]
    private static partial Regex Pattern();
}
