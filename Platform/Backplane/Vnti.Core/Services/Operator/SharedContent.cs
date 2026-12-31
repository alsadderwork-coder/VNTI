using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Vnti.Core.Services.Operator;

/// <summary>
/// ADR-073: the shared traveller home page content the operator edits. Text is language-keyed (English required for
/// every field that is present), like service content. Potential countries is the research data set the portals show
/// (the shape of packages/ui potential-countries.json), kept as raw JSON.
/// </summary>
public sealed record SharedContent(
    SharedHero? Hero,
    IReadOnlyList<SharedStep>? Steps,
    IReadOnlyList<SharedQuestion>? Questions,
    IReadOnlyList<SharedNotice>? Notices,
    JsonElement? PotentialCountries,
    SharedTerms? Terms = null)
{
    public const string DefaultLanguage = "en";
    public const int MaxSteps = 8;
    public const int MaxQuestions = 30;
    public const int MaxNotices = 5;
    public const int MaxLanguages = 12;
    public const int MaxTermsLength = 40_000;
    public const int MaxPotentialCountriesBytes = 512 * 1024;

    /// <summary>The section names a country may hide (Home:SharedContent:HiddenSections).</summary>
    public static readonly string[] Sections = ["hero", "steps", "questions", "notices", "potentialCountries"];

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static SharedContent Empty { get; } = new(null, [], [], [], null);

    public static SharedContent Parse(string json) => JsonSerializer.Deserialize<SharedContent>(json, Json) ?? Empty;

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    /// <summary>What is wrong with the content, in plain words; empty when it may be published.</summary>
    public IReadOnlyList<string> Problems()
    {
        var problems = new List<string>();
        if (Hero is not null)
        {
            Text(problems, "Hero title", Hero.Title, 120, required: true);
            Text(problems, "Hero subtitle", Hero.Subtitle, 400, required: false);
        }

        Count(problems, "steps", Steps?.Count ?? 0, MaxSteps);
        foreach (var (step, i) in (Steps ?? []).Select((s, i) => (s, i + 1)))
        {
            Text(problems, $"Step {i} title", step.Title, 120, required: true);
            Text(problems, $"Step {i} text", step.Text, 600, required: false);
        }

        Count(problems, "questions", Questions?.Count ?? 0, MaxQuestions);
        foreach (var (q, i) in (Questions ?? []).Select((q, i) => (q, i + 1)))
        {
            Text(problems, $"Question {i}", q.Question, 300, required: true);
            Text(problems, $"Answer {i}", q.Answer, 2000, required: true);
        }

        Count(problems, "notices", Notices?.Count ?? 0, MaxNotices);
        foreach (var (n, i) in (Notices ?? []).Select((n, i) => (n, i + 1)))
        {
            Text(problems, $"Notice {i} title", n.Title, 120, required: true);
            Text(problems, $"Notice {i} text", n.Text, 1000, required: false);
            if (n.Level is not ("info" or "warning"))
            {
                problems.Add($"Notice {i} level must be info or warning.");
            }
        }

        if (PotentialCountries is { } data)
        {
            if (data.ValueKind != JsonValueKind.Object || !data.TryGetProperty("countries", out var countries) || countries.ValueKind != JsonValueKind.Array)
            {
                problems.Add("Potential countries must be the research data set: an object with a \"countries\" list.");
            }
            else if (Encoding.UTF8.GetByteCount(data.GetRawText()) > MaxPotentialCountriesBytes)
            {
                problems.Add("Potential countries data is larger than 512 KB.");
            }
        }

        if (Terms is not null)
        {
            Text(problems, "Terms", Terms.Text, MaxTermsLength, required: true);
        }

        return problems;
    }

    /// <summary>
    /// ADR-098: the content ready to publish as <paramref name="version"/>: its terms keep the version they were first
    /// published with until their text changes, so travellers agree again only to a changed text.
    /// </summary>
    public SharedContent Numbered(SharedContent? published, int version) =>
        Terms is null ? this
        : this with { Terms = Terms with { Version = published?.Terms is { } before && Same(before.Text, Terms.Text) ? before.Version : version } };

    private static bool Same(IReadOnlyDictionary<string, string>? a, IReadOnlyDictionary<string, string>? b) =>
        (a?.Count ?? 0) == (b?.Count ?? 0) && (a ?? new Dictionary<string, string>()).All(t => b!.GetValueOrDefault(t.Key) == t.Value);

    /// <summary>The content without the sections a country hides.</summary>
    public SharedContent Without(IEnumerable<string> hidden)
    {
        var set = hidden.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return new SharedContent(
            set.Contains("hero") ? null : Hero,
            set.Contains("steps") ? [] : Steps,
            set.Contains("questions") ? [] : Questions,
            set.Contains("notices") ? [] : Notices,
            set.Contains("potentialCountries") ? null : PotentialCountries,
            Terms);
    }

    private static void Count(List<string> problems, string name, int count, int max)
    {
        if (count > max)
        {
            problems.Add($"At most {max} {name}.");
        }
    }

    private static void Text(List<string> problems, string name, IReadOnlyDictionary<string, string>? value, int max, bool required)
    {
        if (value is null || value.Count == 0)
        {
            if (required)
            {
                problems.Add($"{name} is required in English.");
            }

            return;
        }

        if (value.Count > MaxLanguages)
        {
            problems.Add($"{name} has more than {MaxLanguages} languages.");
        }

        if (required && string.IsNullOrWhiteSpace(value.GetValueOrDefault(DefaultLanguage)))
        {
            problems.Add($"{name} is required in English.");
        }

        foreach (var (language, text) in value)
        {
            if (!LanguageTag(language))
            {
                problems.Add($"{name}: \"{language}\" is not a language tag.");
            }

            if (text is not null && text.Length > max)
            {
                problems.Add($"{name} ({language}) is longer than {max} characters.");
            }
        }
    }

    private static bool LanguageTag(string tag) =>
        tag.Length is >= 2 and <= 12 && tag.All(c => char.IsAsciiLetterOrDigit(c) || c == '-') && char.IsAsciiLetterLower(tag[0]);
}

public sealed record SharedHero(IReadOnlyDictionary<string, string>? Title, IReadOnlyDictionary<string, string>? Subtitle);

public sealed record SharedStep(IReadOnlyDictionary<string, string>? Title, IReadOnlyDictionary<string, string>? Text);

public sealed record SharedQuestion(IReadOnlyDictionary<string, string>? Question, IReadOnlyDictionary<string, string>? Answer);

/// <summary>ADR-098: the terms a traveller agrees to with an application: plain text, an empty line between paragraphs, "## " before a heading.</summary>
/// <param name="Version">The content version this text was first published with; set when it is published.</param>
public sealed record SharedTerms(IReadOnlyDictionary<string, string>? Text, int Version = 0);

/// <param name="Level">info or warning.</param>
public sealed record SharedNotice(IReadOnlyDictionary<string, string>? Title, IReadOnlyDictionary<string, string>? Text, string Level = "info");

/// <summary>The signed payload of a published version.</summary>
public sealed record SharedContentPayload(int Version, DateTimeOffset PublishedAt, SharedContent Content);

/// <summary>
/// ADR-073: compact JWS (ES256) over the published payload, typ vnti-shared-content+jwt. The operator signs with its
/// content key; each home service verifies with the pinned public key before it keeps a copy.
/// </summary>
public static class SharedContentSigning
{
    public const string Type = "vnti-shared-content+jwt";

    public static string Sign(SharedContentPayload payload, ECDsa key)
    {
        ArgumentNullException.ThrowIfNull(key);
        var header = Base64Url(JsonSerializer.SerializeToUtf8Bytes(new { alg = "ES256", typ = Type }));
        var body = Base64Url(JsonSerializer.SerializeToUtf8Bytes(payload, SharedContent.Json));
        var signature = key.SignData(Encoding.ASCII.GetBytes($"{header}.{body}"), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        return $"{header}.{body}.{Base64Url(signature)}";
    }

    /// <summary>The payload when the signature verifies with the key and the header is ours; null otherwise.</summary>
    public static SharedContentPayload? Verify(string jws, ECDsa key)
    {
        ArgumentNullException.ThrowIfNull(key);
        var parts = (jws ?? string.Empty).Split('.');
        if (parts.Length != 3)
        {
            return null;
        }

        try
        {
            var header = JsonNode.Parse(FromBase64Url(parts[0]));
            if (header?["alg"]?.GetValue<string>() != "ES256" || header?["typ"]?.GetValue<string>() != Type)
            {
                return null;
            }

            if (!key.VerifyData(Encoding.ASCII.GetBytes($"{parts[0]}.{parts[1]}"), FromBase64Url(parts[2]), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation))
            {
                return null;
            }

            return JsonSerializer.Deserialize<SharedContentPayload>(FromBase64Url(parts[1]), SharedContent.Json);
        }
        catch (Exception e) when (e is FormatException or JsonException or CryptographicException)
        {
            return null;
        }
    }

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] FromBase64Url(string text)
    {
        var s = text.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(s.PadRight(s.Length + ((4 - (s.Length % 4)) % 4), '='));
    }
}
