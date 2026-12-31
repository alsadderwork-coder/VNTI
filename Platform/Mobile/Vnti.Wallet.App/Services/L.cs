using System.Globalization;
using Vnti.Wallet.Core.Content;
using Vnti.Wallet.Core.Texts;

namespace Vnti.Wallet.App.Services;

/// <summary>
/// The app's words, dates and amounts in the traveller's language (ADR-079): English or Arabic, the phone's language until
/// the traveller chooses. Digits stay Western in Arabic, as on the passport, the payment page and the portal.
/// </summary>
internal static class L
{
    private const string LanguageKey = "language";
    private static TextCatalogue _texts = TextCatalogue.For(Saved ?? DeviceLanguage);

    public static string Language => _texts.Language;

    public static FlowDirection Direction => _texts.IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;

    public static TextCatalogue Texts => _texts;

    /// <summary>The form checks, with their sentences in this language.</summary>
    public static FieldRules Rules { get; private set; } = new(_texts);

    /// <summary>The language the button switches to, by its own name.</summary>
    public static (string Code, string Name) Other => Language == "ar" ? ("en", "English") : ("ar", "العربية");

    private static string? Saved => Preferences.Default.Get<string?>(LanguageKey, null);

    private static string DeviceLanguage
    {
        get
        {
#if ANDROID
            // .NET has no culture data here (InvariantGlobalization); Android knows the phone's language.
            return Android.Content.Res.Resources.System?.Configuration?.Locales.Get(0)?.Language ?? "en";
#else
            return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
#endif
        }
    }

    /// <summary>Changes the language for the screens drawn from now on.</summary>
    public static void Use(string language)
    {
        Preferences.Default.Set(LanguageKey, language);
        _texts = TextCatalogue.For(language);
        Rules = new FieldRules(_texts);
#if ANDROID
        if (Platform.CurrentActivity is { } activity)
        {
            // The words of Android's own dialogs (calendar, clock) follow without starting the activity again.
            var configuration = new Android.Content.Res.Configuration(activity.Resources!.Configuration);
            configuration.SetLocale(Locale);
#pragma warning disable CA1422 // The replacement (CreateConfigurationContext) works only for a new activity; MainActivity uses it.
            activity.Resources.UpdateConfiguration(configuration, activity.Resources.DisplayMetrics);
#pragma warning restore CA1422
        }
#endif
    }

    public static string T(string key, params ReadOnlySpan<(string Name, object? Value)> values) => _texts.T(key, values);

    public static string N(string key, int count) => _texts.N(key, count);

    public static string Status(string? value) => _texts.Status(value);

    /// <summary>A text a country or the operator wrote in several languages, in the reader's.</summary>
    public static string Pick(IReadOnlyDictionary<string, string>? values, string? defaultLanguage = "en", string? fallback = null) =>
        RichBlocks.Pick(values, Language, defaultLanguage) ?? fallback ?? string.Empty;

    /// <summary>A language by its own name.</summary>
    public static string NameOf(string language)
    {
#if ANDROID
        var own = Java.Util.Locale.ForLanguageTag(language)!;
        return own.GetDisplayLanguage(own) is { Length: > 0 } name ? name : language;
#else
        return language;
#endif
    }

    public static string Money(decimal amount, string currency) => $"{amount.ToString("#,0.##", CultureInfo.InvariantCulture)} {currency}";

    public static string Join(IEnumerable<string> items) => string.Join(_texts.IsRightToLeft ? "، " : ", ", items);

    public static string Date(DateOnly date) => Format(date.ToDateTime(TimeOnly.MinValue), "d MMM yyyy");

    public static string Date(DateTimeOffset instant) => Format(instant.LocalDateTime, "d MMM yyyy");

    /// <summary>
    /// ADR-098: the last day of an approval or a card. The service ends it at the last second of that day in UTC, so the
    /// phone's own time zone would show the day after.
    /// </summary>
    public static string EndDate(DateTimeOffset end) => Format(end.UtcDateTime, "d MMM yyyy");

    /// <summary>Two calendar days as one text, such as "1 – 11 Jan 2027", without repeating a month or year both share.</summary>
    public static string Days(DateOnly from, DateOnly to)
    {
        if (from == to)
        {
            return Date(to);
        }

        var first = from.Year != to.Year ? "d MMM yyyy" : from.Month != to.Month ? "d MMM" : "d";
        return $"{Format(from.ToDateTime(TimeOnly.MinValue), first)} – {Date(to)}";
    }

    public static string DateTime(DateTimeOffset instant) => Format(instant.LocalDateTime, "d MMM yyyy HH:mm");

    private static string Format(DateTime local, string pattern)
    {
#if ANDROID
        using var format = new Java.Text.SimpleDateFormat(pattern, Locale);
        using var calendar = Java.Util.Calendar.Instance;
        // Android counts months from 0. The wall-clock parts go in as they are, so no time zone moves the date.
        calendar.Set(local.Year, local.Month - 1, local.Day, local.Hour, local.Minute, local.Second);
        return format.Format(calendar.Time!) ?? local.ToString(pattern, CultureInfo.InvariantCulture);
#else
        return local.ToString(pattern, CultureInfo.InvariantCulture);
#endif
    }

#if ANDROID
    /// <summary>Arabic with Western digits, or British English, as the portal formats them.</summary>
    public static Java.Util.Locale Locale => Java.Util.Locale.ForLanguageTag(Language == "ar" ? "ar-u-nu-latn" : "en-GB")!;
#endif
}
