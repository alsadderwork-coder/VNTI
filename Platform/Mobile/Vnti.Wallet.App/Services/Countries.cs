using System.Globalization;

namespace Vnti.Wallet.App.Services;

/// <summary>Country names for display. Destinations come as ISO 3166 alpha-2, nationalities as Doc 9303 alpha-3.</summary>
public static class Countries
{
    private static readonly Dictionary<string, string> Alpha3 = new(StringComparer.Ordinal)
    {
        ["JAM"] = "JM", ["TTO"] = "TT", ["BRB"] = "BB", ["GUY"] = "GY", ["BHS"] = "BS", ["HTI"] = "HT", ["SUR"] = "SR", ["BLZ"] = "BZ",
        ["JOR"] = "JO", ["ARE"] = "AE", ["SAU"] = "SA", ["GBR"] = "GB", ["USA"] = "US", ["CAN"] = "CA", ["NGA"] = "NG", ["GHA"] = "GH",
        ["KEN"] = "KE", ["RWA"] = "RW", ["UGA"] = "UG", ["SEN"] = "SN", ["CIV"] = "CI", ["AGO"] = "AO", ["ZMB"] = "ZM", ["ZAF"] = "ZA",
    };

    public static string Name(string code)
    {
        var alpha2 = code.Length == 3 && Alpha3.TryGetValue(code, out var two) ? two : code;
#if ANDROID
        // .NET runs without culture data here (InvariantGlobalization), where RegionInfo knows only the code. Android has the names.
        if (alpha2.Length != 2 || !alpha2.All(char.IsAsciiLetter))
        {
            return code;
        }

        using var region = new Java.Util.Locale.Builder().SetRegion(alpha2)!.Build();
        return region?.GetDisplayCountry(Java.Util.Locale.English!) is { Length: > 0 } name ? name : code;
#else
        try
        {
            return alpha2.Length == 2 ? new RegionInfo(alpha2).DisplayName : code;
        }
        catch (ArgumentException)
        {
            return code;
        }
#endif
    }
}
