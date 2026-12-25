using Vnti.Wallet.Core.Texts;

namespace Vnti.Wallet.App.Services;

/// <summary>Country names in the traveller's language. Destinations come as ISO 3166 alpha-2, nationalities as Doc 9303 alpha-3.</summary>
internal static class Countries
{
    private static readonly Dictionary<string, WorldCountry> ByAlpha3 = TextCatalogue.World.ToDictionary(c => c.Alpha3, StringComparer.Ordinal);
    private static readonly Dictionary<string, WorldCountry> ByAlpha2 = TextCatalogue.World.ToDictionary(c => c.Alpha2, StringComparer.Ordinal);

    public static WorldCountry? Find(string? code) =>
        code is null ? null : ByAlpha3.GetValueOrDefault(code) ?? ByAlpha2.GetValueOrDefault(code);

    public static string Name(string? code)
    {
        if (Find(code) is not { } country)
        {
            return code ?? string.Empty;
        }

#if ANDROID
        // .NET runs without culture data here (InvariantGlobalization), where RegionInfo knows only the code. Android has the names.
        using var region = new Java.Util.Locale.Builder().SetRegion(country.Alpha2)!.Build();
        return region?.GetDisplayCountry(L.Locale) is { Length: > 0 } name ? name.Replace(" & ", " and ", StringComparison.Ordinal) : code!;
#else
        try
        {
            return new System.Globalization.RegionInfo(country.Alpha2).DisplayName;
        }
        catch (ArgumentException)
        {
            return code!;
        }
#endif
    }

    /// <summary>The world's countries by name, as choices with their passport code; without the given ones.</summary>
    public static IReadOnlyList<Choice> World(IReadOnlySet<string>? without = null) =>
        [.. TextCatalogue.World.Where(c => without?.Contains(c.Alpha3) != true).Select(c => new Choice(c.Alpha3, Name(c.Alpha3), c.Alpha3)).OrderBy(c => c.Text, ByName)];

    /// <summary>Calling codes for a phone number, by country name.</summary>
    public static IReadOnlyList<Choice> CallingCodes() =>
        [.. TextCatalogue.World.Where(c => c.CallingCode.Length > 0).Select(c => new Choice(c.Alpha2, $"{Name(c.Alpha2)} (+{c.CallingCode.TrimStart('+')})")).OrderBy(c => c.Text, ByName)];

    /// <summary>Alphabetical order in the traveller's language: Å stands with A, not after Z.</summary>
    public static IComparer<string> ByName
    {
        get
        {
#if ANDROID
            var collator = Java.Text.Collator.GetInstance(L.Locale)!;
            return Comparer<string>.Create((a, b) => collator.Compare(a, b));
#else
            return StringComparer.InvariantCultureIgnoreCase;
#endif
        }
    }
}

/// <summary>One option of a list: its value, its text and an optional code shown beside it.</summary>
internal sealed record Choice(string Value, string Text, string? Code = null);
