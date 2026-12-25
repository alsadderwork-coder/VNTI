using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Vnti.Wallet.Core.Texts;

/// <summary>The colours a country chose in its settings (#rrggbb); an empty one follows the country's flag.</summary>
public sealed record ChosenColours(string? Primary = null, string? Accent = null, string? Sidebar = null);

/// <summary>The colours of one screen theme, as #rrggbb.</summary>
/// <param name="Primary">Buttons and links.</param>
/// <param name="OnPrimary">Text on a button.</param>
/// <param name="Active">The open item of the menu.</param>
/// <param name="Tint">The ground of a second button.</param>
/// <param name="OnTint">Text on that ground.</param>
/// <param name="Glow">The far end of the navy panels; white text reads on it.</param>
public sealed record ThemeColours(string Primary, string OnPrimary, string Active, string Tint, string OnTint, string Glow);

/// <summary>
/// A member country's look (ADR-077): the colours it chose, else those of its flag, made readable on the light or dark
/// ground. The same rules and numbers as the portal's packages/ui/src/branding.ts; portal-colours.json in the unit tests
/// holds what the portal works out.
/// </summary>
public sealed partial record CountryColours(string Primary, string Accent, string Sidebar, IReadOnlyList<string> Stripes)
{
    private const string Ink = "#0b1020";
    private const string White = "#ffffff";
    private static readonly Dictionary<string, CountryColours> Flags = Embedded.Read<Dictionary<string, CountryColours>>("web.colours.json", JsonSerializerOptions.Web);

    // What Country settings wrote by themselves before ADR-077; not a choice of the country.
    private static readonly ChosenColours FormerDefaults = new("#2563eb", "#0ea5e9", "#0f172a");

    public static CountryColours Vnti => Flags["VNTI"];

    public static CountryColours Of(ChosenColours? colours, string? country)
    {
        var flag = Flags.GetValueOrDefault(country?.ToUpperInvariant() ?? string.Empty) ?? Vnti;
        var chosen = new ChosenColours(Valid(colours?.Primary), Valid(colours?.Accent), Valid(colours?.Sidebar));
        if (chosen == FormerDefaults || chosen == new ChosenColours())
        {
            return flag;
        }

        var (primary, accent, sidebar) = (chosen.Primary ?? flag.Primary, chosen.Accent ?? flag.Accent, chosen.Sidebar ?? chosen.Primary ?? flag.Sidebar);
        var same = primary == flag.Primary && accent == flag.Accent && sidebar == flag.Sidebar;
        return new CountryColours(primary, accent, sidebar, same ? flag.Stripes : [.. new[] { primary, accent, sidebar }.Distinct()]);
    }

    public ThemeColours For(bool dark)
    {
        var ground = dark ? "#141d33" : "#f0f0f2";
        var menu = dark ? "#0e152a" : White;
        // A black flag colour lightened until it just reads is grey, and a grey button looks switched off: near white instead.
        string Shade(string colour, string on) => dark && IsNeutral(colour) ? "#eceef4" : Readable(colour, on, 5.2);
        var primary = Shade(Primary, ground);
        var active = Shade(Sidebar, menu);
        var tint = Mix(active, menu, dark ? 0.2 : 0.1);
        return new ThemeColours(primary, Contrast(White, primary) >= 4.5 ? White : Ink, active, tint, Readable(active, tint, 4.5), Readable(Primary, White, 4.5));
    }

    /// <summary>Part of one colour over another, as #rrggbb.</summary>
    public static string Mix(string colour, string over, double share)
    {
        var (a, b) = (Rgb(colour), Rgb(over));
        return "#" + string.Concat(a.Zip(b, (x, y) => ((int)Math.Floor((x * share) + (y * (1 - share)) + 0.5)).ToString("x2", CultureInfo.InvariantCulture)));
    }

    /// <summary>The WCAG 2.2 contrast ratio.</summary>
    public static double Contrast(string a, string b)
    {
        var (x, y) = (Luminance(a), Luminance(b));
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    /// <summary>The colour itself when it reads on the ground, else the nearest darker or lighter shade that does.</summary>
    private static string Readable(string colour, string ground, double ratio)
    {
        var towards = Luminance(ground) > 0.18 ? "#000000" : White;
        for (var share = 1.0; share > 0; share -= 0.04)
        {
            var shade = Mix(colour, towards, share);
            if (Contrast(shade, ground) >= ratio)
            {
                return shade;
            }
        }

        return towards;
    }

    private static double Luminance(string colour)
    {
        var c = Rgb(colour).Select(v => v / 255.0).Select(v => v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4)).ToArray();
        return (0.2126 * c[0]) + (0.7152 * c[1]) + (0.0722 * c[2]);
    }

    private static bool IsNeutral(string colour) => Rgb(colour) is var c && c.Max() - c.Min() < 16;

    private static int[] Rgb(string colour) => [Channel(colour, 1), Channel(colour, 3), Channel(colour, 5)];

    private static int Channel(string colour, int at) => int.Parse(colour.AsSpan(at, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);

    private static string? Valid(string? colour) => colour is not null && Hex().IsMatch(colour) ? colour.ToLowerInvariant() : null;

    [GeneratedRegex("^#[0-9a-fA-F]{6}\\z")]
    private static partial Regex Hex();
}
