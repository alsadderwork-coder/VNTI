using Vnti.Wallet.Core.Texts;

namespace Vnti.Wallet.App.Pages;

/// <summary>
/// The app in the colours of the country that keeps the profile, as its portal has them (ADR-077, ADR-080): buttons, links,
/// the open tab, the page headers and the thin line of the flag. The VNTI mark, the layout and the meaning of red, amber and
/// green stay the same everywhere. Before a country is chosen the app has VNTI's own colours. The styles in App.xaml take
/// the colours by name, so a page follows when they change.
/// </summary>
internal static class CountryLook
{
    private static readonly (ThemeColours Light, ThemeColours Dark) Vnti = (
        new("#2563eb", "#ffffff", "#2563eb", "#e6f0ff", "#033069", "#1d4ed8"),
        new("#4f8bff", "#ffffff", "#4f8bff", "#1b2640", "#b6ccff", "#1d4ed8"));

    private static string? _country;

    /// <summary>From here on the app shows this country's colours; null for VNTI's own.</summary>
    public static void Use(string? country)
    {
        _country = country;
        Refresh();
    }

    /// <summary>Works the colours out again: the phone went light or dark, or the reading direction changed.</summary>
    public static void Refresh()
    {
        if (Application.Current is { } app)
        {
            Put(app.Resources, _country);
        }
    }

    /// <summary>One page in the colours of another country: the service a destination publishes.</summary>
    public static void Dress(Page page, string country) => Put(page.Resources, country);

    /// <summary>Keeps what the countries chose, so the next start has the right colours at once.</summary>
    public static void Learn(IEnumerable<CountryProfileView> profiles)
    {
        var changed = false;
        foreach (var profile in profiles)
        {
            var (key, now) = (Key(profile.Country), Write(profile.Colours));
            if (Preferences.Default.Get(key, string.Empty) != now)
            {
                Preferences.Default.Set(key, now);
                changed = true;
            }
        }

        if (changed)
        {
            MainThread.BeginInvokeOnMainThread(Refresh);
        }
    }

    private static void Put(ResourceDictionary resources, string? country)
    {
        var dark = Ui.IsDark;
        var look = country is null ? CountryColours.Vnti : CountryColours.Of(Read(Preferences.Default.Get(Key(country), string.Empty)), country);
        var colours = country is null ? dark ? Vnti.Dark : Vnti.Light : look.For(dark);
        resources["Primary"] = Color.FromArgb(colours.Primary);
        resources["OnPrimary"] = Color.FromArgb(colours.OnPrimary);
        resources["PrimarySoft"] = Color.FromArgb(CountryColours.Mix(colours.Primary, dark ? "#121a2e" : "#ffffff", 0.5));
        resources["Active"] = Color.FromArgb(colours.Active);
        resources["Tint"] = Color.FromArgb(colours.Tint);
        resources["OnTint"] = Color.FromArgb(colours.OnTint);
        resources["Panel"] = country is null ? Ui.BrandGradient : Panel(dark ? "#12285a" : "#0d2b5e", colours.Glow);
        resources["FlagRibbon"] = Ribbon(look.Stripes);
    }

    /// <summary>Navy, warming to the country's own colour at the end of the line.</summary>
    private static LinearGradientBrush Panel(string navy, string glow)
    {
        var (start, end) = L.Direction == FlowDirection.RightToLeft ? (new Point(1, 0), new Point(0, 0.2)) : (new Point(0, 0), new Point(1, 0.2));
        return new LinearGradientBrush(
            [new GradientStop(Color.FromArgb(navy), 0), new GradientStop(Color.FromArgb(navy), 0.45f), new GradientStop(Color.FromArgb(CountryColours.Mix(glow, navy, 0.6)), 1)], start, end);
    }

    /// <summary>The flag's stripes side by side, from the left in every language, as a flag is flown.</summary>
    private static LinearGradientBrush Ribbon(IReadOnlyList<string> stripes)
    {
        var stops = new GradientStopCollection();
        for (var i = 0; i < stripes.Count; i++)
        {
            var colour = Color.FromArgb(stripes[i]);
            stops.Add(new GradientStop(colour, (float)i / stripes.Count));
            stops.Add(new GradientStop(colour, (float)(i + 1) / stripes.Count));
        }

        return new LinearGradientBrush(stops, new Point(0, 0), new Point(1, 0));
    }

    private static string Key(string country) => $"colours_{country}";

    private static string Write(ChosenColours? colours) => colours is null ? string.Empty : $"{colours.Primary}|{colours.Accent}|{colours.Sidebar}";

    private static ChosenColours? Read(string saved) => saved.Split('|') is [var primary, var accent, var sidebar] ? new ChosenColours(primary, accent, sidebar) : null;
}
