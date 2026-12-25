using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Vnti.Wallet.Core.Texts;

namespace Vnti.Wallet.Core.Research;

public sealed record ResearchSource(string Title, string Url);

public sealed record ResearchMeta(
    string Title,
    string Version,
    DateOnly AsOf,
    string Status,
    Dictionary<string, string> EvidenceLabels,
    Dictionary<string, string> Confidence,
    Dictionary<string, string> Tiers,
    Dictionary<string, string> PropositionTypes,
    IReadOnlyList<string> ResearchGroups,
    IReadOnlyList<string> Caveats,
    Dictionary<string, string> ResearchDepth,
    string? PublicContent = null);

public sealed record ScoringDimension(string Code, string Name, Dictionary<string, string> Levels);

public sealed record DimensionScore(int Score, bool LowConfidence, string Justification, IReadOnlyList<ResearchSource> Sources);

public sealed record CountryScore(Dictionary<string, DimensionScore> Dimensions, int Total, int TotalWithoutD2, string PropositionType);

public sealed record ProfileFinding(string Finding, IReadOnlyList<string> Labels, IReadOnlyList<string> Confidence, IReadOnlyList<ResearchSource> Sources)
{
    public bool IsResearched => !Finding.TrimStart().StartsWith("not researched", StringComparison.OrdinalIgnoreCase);
}

public sealed record CandidateCountry(
    string Iso2,
    string Name,
    string ResearchGroup,
    string SubRegion,
    IReadOnlyList<string> Blocs,
    string ResearchDepth,
    string Tier,
    CountryScore Score,
    Dictionary<string, ProfileFinding> Profile,
    IReadOnlyList<string> Conclusions);

public sealed record SupportingAgreement(
    string Name,
    string Category,
    string Region,
    string Participants,
    string Institution,
    string InformationExchanged,
    string LegalBasis,
    string Status,
    IReadOnlyList<ResearchSource> Sources,
    string Confidence,
    string RelevanceToVnti,
    string HowItSupportsVnti);

public sealed record BenchmarkProgramme(
    string Id,
    string Name,
    string Operator,
    string Model,
    string Countries,
    string Eligibility,
    string Scale,
    string Fee,
    string Validity,
    string Benefit,
    string VisaEffect,
    string Decisions,
    string DataModel,
    string Credential,
    IReadOnlyList<ResearchSource> Sources,
    string Confidence)
{
    public bool IsVnti => Id == "vnti";
}

public sealed record FeatureRow(string Feature, Dictionary<string, string> Values);

public sealed record Benchmark(IReadOnlyList<BenchmarkProgramme> Programmes, IReadOnlyList<FeatureRow> FeatureMatrix);

public sealed record FeeLine(string Line, string SetBy, string PaidTo, string Notes);

public sealed partial record BenchmarkFee(string Programme, string Fee, decimal? ValidityYears, string PerYear, string? Source, string Confidence)
{
    /// <summary>The cost per year when the text states an amount in US dollars or says free; else nothing to compare.</summary>
    public decimal? PerYearUsd =>
        PerYear.TrimStart().StartsWith("free", StringComparison.OrdinalIgnoreCase) ? 0
        : Dollars().Match(PerYear) is { Success: true } m ? decimal.Parse(m.Groups[1].Value.Replace(",", string.Empty, StringComparison.Ordinal), CultureInfo.InvariantCulture)
        : null;

    [GeneratedRegex(@"USD\s*([\d,]+(?:\.\d+)?)")]
    private static partial Regex Dollars();
}

public sealed record Pricing(
    string Status,
    IReadOnlyList<FeeLine> FeeModel,
    IReadOnlyList<string> GovernmentRevenue,
    IReadOnlyList<string> Principles,
    IReadOnlyList<BenchmarkFee> BenchmarkFees,
    IReadOnlyList<string>? Sources = null);

/// <summary>A piece of research text: plain words, or a link.</summary>
public sealed record TextPart(string Text, string? Link = null);

/// <summary>
/// The research behind the page "Potential member countries", the same file as the portal's (web.research.json). Scores are
/// market scores of countries; nothing here scores a traveller.
/// </summary>
public sealed partial record PotentialCountries(
    ResearchMeta Meta,
    IReadOnlyList<ScoringDimension> ScoringDimensions,
    IReadOnlyList<CandidateCountry> Countries,
    IReadOnlyList<SupportingAgreement> Agreements,
    Benchmark Benchmark,
    IReadOnlyList<string> KeyFindings,
    Pricing? Pricing = null)
{
    private static readonly JsonSerializerOptions Strict = new(JsonSerializerDefaults.Web) { RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true };

    /// <summary>What the operator published (ADR-073) when it is a complete data set, else the one built into the app.</summary>
    public static PotentialCountries From(JsonElement? published)
    {
        if (published is { ValueKind: JsonValueKind.Object } data)
        {
            try
            {
                return data.Deserialize<PotentialCountries>(Strict) ?? BuiltIn();
            }
            catch (JsonException)
            {
                // Another shape than this version of the app knows.
            }
        }

        return BuiltIn();
    }

    public static PotentialCountries BuiltIn() => Embedded.Read<PotentialCountries>("web.research.json", Strict);

    public int HighestScore => ScoringDimensions.Count * 5;

    public string FirstTier => Meta.Tiers.Keys.First();

    /// <summary>The best score first, then by name.</summary>
    public IReadOnlyList<CandidateCountry> Ranked => [.. Countries.OrderByDescending(c => c.Score.Total).ThenBy(c => c.Name, StringComparer.Ordinal)];

    /// <summary>The tiers that have a country, in the order of the legend.</summary>
    public IReadOnlyList<string> Tiers => [.. Meta.Tiers.Keys.Where(t => Countries.Any(c => c.Tier == t))];

    public IReadOnlyList<string> Propositions => [.. Countries.Select(c => c.Score.PropositionType).Distinct()];

    /// <summary>Every profile field any country has; a country without one shows it as not researched.</summary>
    public IReadOnlyList<string> ProfileFields => [.. Countries.SelectMany(c => c.Profile.Keys).Distinct()];

    /// <summary>Research text as plain words and https links; other Markdown marks are taken out.</summary>
    public static IReadOnlyList<TextPart> Parts(string? text)
    {
        var value = text ?? string.Empty;
        List<TextPart> parts = [];
        var last = 0;
        foreach (Match match in MarkdownLink().Matches(value))
        {
            if (match.Index > last)
            {
                parts.Add(new TextPart(Plain(value[last..match.Index])));
            }

            parts.Add(new TextPart(Plain(match.Groups[1].Value), match.Groups[2].Value));
            last = match.Index + match.Length;
        }

        if (last < value.Length)
        {
            parts.Add(new TextPart(Plain(value[last..])));
        }

        return parts;
    }

    private static string Plain(string text) => Heading().Replace(Emphasis().Replace(Marks().Replace(text, string.Empty), "$1$2"), string.Empty);

    [GeneratedRegex(@"\[([^\]]+)\]\((https?://[^\s)]+)\)")]
    private static partial Regex MarkdownLink();

    [GeneratedRegex(@"\*\*|__|`")]
    private static partial Regex Marks();

    [GeneratedRegex(@"(^|\s)[*_](\S[^*_]*\S|\S)[*_](?=\s|$|[.,;:])")]
    private static partial Regex Emphasis();

    [GeneratedRegex(@"^#+\s*", RegexOptions.Multiline)]
    private static partial Regex Heading();
}
