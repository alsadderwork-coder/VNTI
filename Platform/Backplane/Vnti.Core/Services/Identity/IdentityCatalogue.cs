using System.Globalization;
using System.Text;

namespace Vnti.Core.Services.Identity;

/// <summary>
/// A document type a traveller can hold (FR-ID-006). Only a travel document binds an authorisation; the
/// passport alone drives identity verification; the others are supporting documents a product may ask for.
/// Codes are VNTI codes, not MRZ document codes.
/// </summary>
public sealed record DocumentTypeDefinition(string Code, string Label, bool TravelDocument);

public static class DocumentTypes
{
    public const string Passport = "P";
    public const string NationalIdentity = "ID";
    public const string ResidencePermit = "RP";

    public static readonly IReadOnlyList<DocumentTypeDefinition> Defaults =
    [
        new(Passport, "Passport", TravelDocument: true),
        new(NationalIdentity, "National identity card", TravelDocument: true),
        new(ResidencePermit, "Residence permit", TravelDocument: false),
    ];

    /// <summary>True for a built-in travel document type: the passport, and the national identity card (ADR-033 R1).</summary>
    public static bool IsTravelDocument(string? code) => Defaults.Any(t => t.TravelDocument && t.Code == code);
}

/// <summary>The deployment's document types: the defaults plus configured ones (configuration may add, not remove, types).</summary>
public sealed class DocumentTypeCatalogue
{
    private readonly Dictionary<string, DocumentTypeDefinition> types;

    public DocumentTypeCatalogue(IEnumerable<DocumentTypeDefinition>? configured)
    {
        types = DocumentTypes.Defaults.ToDictionary(t => t.Code, StringComparer.Ordinal);
        foreach (var type in configured ?? [])
        {
            var code = type.Code.Trim().ToUpperInvariant();
            if (code.Length is < 1 or > 4 || !code.All(char.IsAsciiLetterOrDigit) || types.ContainsKey(code))
            {
                throw new InvalidOperationException($"Document type '{type.Code}' is invalid or duplicates a built-in type.");
            }

            // Configured types are supporting documents: only the built-in passport and identity card are travel documents.
            types[code] = type with { Code = code, TravelDocument = false };
        }
    }

    public IReadOnlyList<DocumentTypeDefinition> All => types.Values.ToList();

    public DocumentTypeDefinition? Find(string? code) => code is null ? null : types.GetValueOrDefault(code.Trim().ToUpperInvariant());
}

/// <summary>Why a name variant is held (FR-ID-005).</summary>
public static class NamePurposes
{
    /// <summary>The name in the traveller's own script, such as Arabic.</summary>
    public const string Native = "native";

    /// <summary>Another name the traveller is known by.</summary>
    public const string Alias = "alias";

    /// <summary>A former name, such as before marriage.</summary>
    public const string Previous = "previous";

    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal) { Native, Alias, Previous };
}

/// <summary>
/// Scripts accepted for name variants (ISO 15924 codes). The check is that every letter belongs to the
/// script; spaces, hyphens and apostrophes are allowed. It does not judge whether a transliteration is right.
/// </summary>
public static class NameScripts
{
    public const string Latin = "Latn";
    public const string Arabic = "Arab";

    private static readonly Dictionary<string, Func<int, bool>> Ranges = new(StringComparer.Ordinal)
    {
        [Latin] = c => c is (>= 'A' and <= 'Z') or (>= 'a' and <= 'z') or (>= 0x00C0 and <= 0x024F) && c is not (0x00D7 or 0x00F7),
        [Arabic] = c => c is (>= 0x0600 and <= 0x06FF) or (>= 0x0750 and <= 0x077F) or (>= 0x08A0 and <= 0x08FF) or (>= 0xFB50 and <= 0xFDFF) or (>= 0xFE70 and <= 0xFEFF),
        ["Cyrl"] = c => c is >= 0x0400 and <= 0x052F,
        ["Grek"] = c => c is >= 0x0370 and <= 0x03FF,
        ["Hebr"] = c => c is >= 0x0590 and <= 0x05FF,
        ["Deva"] = c => c is >= 0x0900 and <= 0x097F,
        ["Thai"] = c => c is >= 0x0E00 and <= 0x0E7F,
        ["Hani"] = c => c is (>= 0x4E00 and <= 0x9FFF) or (>= 0x3400 and <= 0x4DBF),
    };

    public static IReadOnlyCollection<string> All => Ranges.Keys;

    public static bool IsKnown(string? script) => script is not null && Ranges.ContainsKey(script);

    public static bool Fits(string script, string text)
    {
        if (!Ranges.TryGetValue(script, out var inScript) || string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        foreach (var rune in text.EnumerateRunes())
        {
            var category = Rune.GetUnicodeCategory(rune);
            if (category is UnicodeCategory.SpaceSeparator || rune.Value is '-' or '\'' or 0x2019)
            {
                continue;
            }

            // Combining marks (such as Arabic harakat) belong to the letter before them.
            if (category is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark)
            {
                continue;
            }

            if (!inScript(rune.Value))
            {
                return false;
            }
        }

        return true;
    }
}
