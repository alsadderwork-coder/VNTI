using Vnti.Wallet.Core.Texts;

namespace Vnti.Wallet.App.Services;

/// <summary>Phone numbers with the numbering plans Android carries; no library of our own is needed.</summary>
internal static class PhoneNumbers
{
    /// <summary>The number in E.164 form (+18765550100), or null when it is not a valid number of that country.</summary>
    public static string? E164(string number, string? country)
    {
#if ANDROID
        return country is null ? null : Android.Telephony.PhoneNumberUtils.FormatNumberToE164(number, country);
#else
        var digits = string.Concat(number.Where(char.IsAsciiDigit));
        return number.TrimStart().StartsWith('+') && digits.Length is >= 7 and <= 15 ? $"+{digits}" : null;
#endif
    }

    /// <summary>The country of a stored number: the preferred one when its calling code fits (+1 is shared), else the first with that code.</summary>
    public static string? CountryOf(string? stored, string? preferred)
    {
        if (string.IsNullOrEmpty(stored))
        {
            return null;
        }

        bool Fits(WorldCountry c) => c.CallingCode.Length > 0 && stored.StartsWith($"+{c.CallingCode}", StringComparison.Ordinal) && E164(stored, c.Alpha2) is not null;
        return Countries.Find(preferred) is { } p && Fits(p) ? p.Alpha2
            : TextCatalogue.World.Where(Fits).OrderByDescending(c => c.CallingCode.Length).FirstOrDefault()?.Alpha2;
    }

    /// <summary>The number as typed after the calling code.</summary>
    public static string? National(string? stored, string? country) =>
        stored is not null && Countries.Find(country) is { } c && stored.StartsWith($"+{c.CallingCode}", StringComparison.Ordinal) ? stored[(c.CallingCode.Length + 1)..] : stored;
}
