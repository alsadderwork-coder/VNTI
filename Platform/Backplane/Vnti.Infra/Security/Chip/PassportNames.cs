namespace Vnti.Infra.Security.Chip;

/// <summary>
/// ADR-083: the traveller types one name, as written in the passport; officers and destinations keep surname and given
/// names apart, as Doc 9303 does. The passport itself decides where the name divides; until it was read, the last word is
/// taken as the surname.
/// </summary>
public static class PassportNames
{
    public static string Full(string givenNames, string surname) => $"{givenNames} {surname}".Trim();

    /// <summary>
    /// The parts of a typed name. A name with the same words as <paramref name="current"/> keeps its division. A single
    /// word is a surname without given names (Doc 9303 Part 3: one name goes into the primary identifier).
    /// </summary>
    public static (string GivenNames, string Surname) Split(string fullName, (string GivenNames, string Surname)? current = null)
    {
        var words = Words(fullName);
        if (current is { } known && Words(Full(known.GivenNames, known.Surname)).SequenceEqual(words, StringComparer.OrdinalIgnoreCase))
        {
            return known;
        }

        return words.Length == 0 ? (string.Empty, string.Empty) : (string.Join(' ', words[..^1]), words[^1]);
    }

    /// <summary>
    /// The parts of a typed name as this passport divides it, or null when the passport shows another name. The name may
    /// be typed with the given names or the surname first. Only a name field that is full to its last position may hold a
    /// shortened name (Doc 9303 Part 4, truncation of names); then every printed word has to begin a typed word, in order.
    /// </summary>
    public static (string GivenNames, string Surname)? Fit(MrzHolder mrz, string fullName)
    {
        ArgumentNullException.ThrowIfNull(mrz);
        var words = Words(fullName);
        var parts = mrz.Names.Split("<<", 2, StringSplitOptions.None);
        var surname = parts[0];
        var given = parts.Length > 1 ? parts[1].Trim('<') : string.Empty;
        // The surname alone filled the field: the given names are not shown.
        var givenCutOff = mrz.NamesFull && parts.Length == 1;
        foreach (var shortened in mrz.NamesFull ? new[] { false, true } : [false])
        {
            for (var i = words.Length; i >= 0; i--)
            {
                var (first, second) = (string.Join(' ', words[..i]), string.Join(' ', words[i..]));
                if (Same(second, surname, shortened) && (givenCutOff || Same(first, given, shortened)))
                {
                    return (first, second);
                }

                if (Same(first, surname, shortened) && (givenCutOff || Same(second, given, shortened)))
                {
                    return (second, first);
                }
            }
        }

        return null;
    }

    private static bool Same(string typed, string printed, bool shortened)
    {
        foreach (var expanded in new[] { false, true })
        {
            var written = MrzHolderCheck.ToMrz(typed, expanded);
            if (written == printed || (shortened && ShortenedTo(written, printed)))
            {
                return true;
            }
        }

        return false;
    }

    private static bool ShortenedTo(string written, string printed)
    {
        var typed = written.Split('<', StringSplitOptions.RemoveEmptyEntries);
        var shown = printed.Split('<', StringSplitOptions.RemoveEmptyEntries);
        if (shown.Length == 0 || typed.Length < shown.Length || !typed[0].StartsWith(shown[0], StringComparison.Ordinal))
        {
            return false;
        }

        var next = 1;
        foreach (var word in shown.Skip(1))
        {
            while (next < typed.Length && !typed[next].StartsWith(word, StringComparison.Ordinal))
            {
                next++;
            }

            if (next++ >= typed.Length)
            {
                return false;
            }
        }

        return true;
    }

    private static string[] Words(string name) => name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
}
