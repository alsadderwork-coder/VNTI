using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Vnti.Wallet.Core.Texts;

/// <summary>A country of the world: its passport code (ICAO Doc 9303, alpha-3), its alpha-2 code and its phone calling code (empty when it has none of its own).</summary>
public sealed record WorldCountry(string Alpha3, string Alpha2, string CallingCode);

/// <summary>
/// The words of the app in one language (ADR-079). The traveller portal's texts are embedded as its build exports them
/// (Platform/Frontplane/Vnti.Web.Traveller/scripts/app-texts.mjs), so the web and the app say the same; texts only the app
/// needs are in app.en.json and app.ar.json, whose keys begin with "app.". A missing text falls back to English, then to its key.
/// </summary>
public sealed partial class TextCatalogue
{
    public static readonly IReadOnlyList<string> Languages = ["en", "ar"];
    private static readonly Dictionary<string, TextCatalogue> Loaded = Languages.ToDictionary(l => l, l => new TextCatalogue(l), StringComparer.Ordinal);
    private readonly Dictionary<string, string> _texts;

    private TextCatalogue(string language)
    {
        Language = language;
        _texts = Read<Dictionary<string, string>>($"web.{language}.json");
        foreach (var (key, text) in Read<Dictionary<string, string>>($"app.{language}.json"))
        {
            _texts.Add(key, text);
        }
    }

    public static IReadOnlyList<WorldCountry> World { get; } = [.. Read<List<string[]>>("web.countries.json").Select(c => new WorldCountry(c[0], c[1], c[2]))];

    public string Language { get; }

    public bool IsRightToLeft => Language == "ar";

    public IReadOnlyCollection<string> Keys => _texts.Keys;

    /// <summary>The catalogue of a language tag ("ar-JO" is Arabic); English for a language the app does not speak.</summary>
    public static TextCatalogue For(string? language) => Loaded.GetValueOrDefault(language?.Split('-')[0].ToLowerInvariant() ?? "en") ?? Loaded["en"];

    public static bool Speaks(string? language) => language is not null && Loaded.ContainsKey(language.Split('-')[0].ToLowerInvariant());

    public bool Has(string key) => _texts.ContainsKey(key) || Loaded["en"]._texts.ContainsKey(key);

    /// <summary>The text of a key with its {name} placeholders filled in.</summary>
    public string T(string key, params ReadOnlySpan<(string Name, object? Value)> values)
    {
        var text = _texts.GetValueOrDefault(key) ?? Loaded["en"]._texts.GetValueOrDefault(key) ?? key;
        foreach (var (name, value) in values)
        {
            text = text.Replace($"{{{name}}}", Isolated(Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty), StringComparison.Ordinal);
        }

        return text;
    }

    /// <summary>A counted noun: the form of the key that the language's plural rules ask for (Unicode CLDR, whole numbers).</summary>
    public string N(string key, int count)
    {
        var form = Language == "ar"
            ? count switch { 1 => "one", 2 => "two", _ when count % 100 is >= 3 and <= 10 => "few", _ => "other" }
            : count == 1 ? "one" : "other";
        return T($"{key}.{form}", ("count", count));
    }

    /// <summary>A status or other value of the service: its text when there is one, else the value split into words.</summary>
    public string Status(string? value)
    {
        var key = $"status.{value ?? "Unknown"}";
        return Has(key) ? T(key) : WordStart().Replace(value ?? string.Empty, "$1 $2");
    }

    // A value in the other script, such as a name in Latin letters inside an Arabic sentence, is isolated. Otherwise it
    // pulls the numbers and punctuation after it along (as in the portal's i18n.ts).
    private string Isolated(string value) =>
        (IsRightToLeft ? value.Any(char.IsAsciiLetter) : value.Any(c => c is >= '\u0590' and <= '\u06FF')) ? $"\u2068{value}\u2069" : value;

    private static T Read<T>(string name)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream($"texts/{name}") ?? throw new InvalidOperationException($"The texts {name} are not in the app.");
        return JsonSerializer.Deserialize<T>(stream) ?? throw new InvalidOperationException($"The texts {name} are empty.");
    }

    [GeneratedRegex("([a-z])([A-Z])")]
    private static partial Regex WordStart();
}
