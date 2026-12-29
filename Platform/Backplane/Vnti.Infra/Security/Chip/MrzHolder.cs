using System.Globalization;
using System.Text;

namespace Vnti.Infra.Security.Chip;

/// <summary>
/// The holder's data printed in a machine readable zone (ICAO Doc 9303 Parts 4 and 5), as read from DG1 or from the
/// visual MRZ. Names are in MRZ form ("SURNAME&lt;&lt;GIVEN&lt;NAMES"); <see cref="NamesFull"/> is true when the name
/// field has no filler at its end, so the names may have been truncated. Date of birth is YYMMDD, '&lt;' where unknown.
/// </summary>
public sealed record MrzHolder(string Names, bool NamesFull, string DateOfBirth, string Nationality);

/// <summary>
/// ADR-063 (walkthrough item 6): the name, date of birth and nationality the traveller typed must be the ones in the
/// document's MRZ. Names are compared after the Doc 9303 Part 3 rules for the MRZ: upper case, letters without
/// diacritics, any other character as a filler; a full name field may be a truncation of the typed name. ADR-083: the
/// same words divided or ordered differently are the same name (<see cref="PassportNames.Fit"/>).
/// </summary>
public static class MrzHolderCheck
{
    /// <summary>The holder data of a TD3 (88 characters) or TD1 (90 characters) MRZ; null for any other length.</summary>
    public static MrzHolder? Read(string? mrz)
    {
        switch (mrz?.Length)
        {
            case 88:
                {
                    var names = mrz.Substring(5, 39);
                    return new MrzHolder(names.TrimEnd('<'), names[^1] != '<', mrz.Substring(57, 6), Country(mrz.Substring(54, 3)));
                }

            case 90:
                {
                    var names = mrz.Substring(60, 30);
                    return new MrzHolder(names.TrimEnd('<'), names[^1] != '<', mrz.Substring(30, 6), Country(mrz.Substring(45, 3)));
                }

            default:
                return null;
        }
    }

    /// <summary>
    /// A state code of the MRZ as alpha-3: Germany prints "D" (Doc 9303 Part 3), every other state its alpha-3 code.
    /// </summary>
    public static string Country(string code)
    {
        var trimmed = code.TrimEnd('<');
        return trimmed == "D" ? "DEU" : trimmed;
    }

    /// <summary>The parts that differ: "surname", "givenNames", "dateOfBirth", "nationality"; empty when all match.</summary>
    public static IReadOnlyList<string> Mismatches(MrzHolder mrz, string surname, string givenNames, DateOnly dateOfBirth, string nationality)
    {
        var problems = new List<string>();
        // Either transliteration a state may use (Doc 9303 Part 3: for example Ä as A or AE) is accepted.
        var forms = Transliterations.Select(expanded => (Surname: ToMrz(surname, expanded), Given: ToMrz(givenNames, expanded))).Distinct().ToList();
        if (!forms.Any(f => NamesMatch(mrz, f.Surname, f.Given)) && PassportNames.Fit(mrz, PassportNames.Full(givenNames, surname)) is null)
        {
            var parts = mrz.Names.Split("<<", 2, StringSplitOptions.None);
            var mrzSurname = parts[0];
            var mrzGiven = parts.Length > 1 ? parts[1].TrimStart('<') : string.Empty;
            if (!forms.Any(f => f.Surname == mrzSurname || (mrz.NamesFull && parts.Length == 1 && f.Surname.StartsWith(mrzSurname, StringComparison.Ordinal))))
            {
                problems.Add("surname");
            }

            if (!forms.Any(f => f.Given == mrzGiven || (mrz.NamesFull && f.Given.StartsWith(mrzGiven, StringComparison.Ordinal))))
            {
                problems.Add("givenNames");
            }

            if (problems.Count == 0)
            {
                problems.Add("surname");
            }
        }

        var typedDob = dateOfBirth.ToString("yyMMdd", CultureInfo.InvariantCulture);
        for (var i = 0; i < 6; i++)
        {
            if (mrz.DateOfBirth[i] != '<' && mrz.DateOfBirth[i] != typedDob[i])
            {
                problems.Add("dateOfBirth");
                break;
            }
        }

        if (!string.Equals(mrz.Nationality, nationality, StringComparison.OrdinalIgnoreCase))
        {
            problems.Add("nationality");
        }

        return problems;
    }

    private static bool NamesMatch(MrzHolder mrz, string surname, string given)
    {
        var typed = given.Length == 0 ? surname : $"{surname}<<{given}";
        return mrz.Names == typed || (mrz.NamesFull && typed.StartsWith(mrz.Names, StringComparison.Ordinal));
    }

    private static readonly bool[] Transliterations = [false, true];

    private static readonly Dictionary<char, string> Expanded = new()
    {
        ['Ä'] = "AE", ['Ö'] = "OE", ['Ü'] = "UE", ['Å'] = "AA", ['Æ'] = "AE", ['Ø'] = "OE", ['ß'] = "SS", ['Þ'] = "TH", ['Œ'] = "OE", ['Ĳ'] = "IJ",
    };

    /// <summary>
    /// Latin letters with diacritics as Doc 9303 Part 3 writes them in the MRZ (the deployment runs with invariant
    /// globalization, so Unicode normalisation cannot be used for this).
    /// </summary>
    private static readonly Dictionary<char, string> Plain = BuildPlain();

    private static Dictionary<char, string> BuildPlain()
    {
        var groups = new (string Letters, string Written)[]
        {
            ("ÀÁÂÃÄÅĀĂĄ", "A"), ("ÇĆĈĊČ", "C"), ("ÐĎĐ", "D"), ("ÈÉÊËĒĔĖĘĚ", "E"), ("ĜĞĠĢ", "G"), ("ĤĦ", "H"),
            ("ÌÍÎÏĨĪĬĮİ", "I"), ("Ĵ", "J"), ("Ķ", "K"), ("ĹĻĽĿŁ", "L"), ("ÑŃŅŇŊ", "N"), ("ÒÓÔÕÖØŌŎŐ", "O"),
            ("ŔŖŘ", "R"), ("ŚŜŞŠ", "S"), ("ŢŤŦ", "T"), ("ÙÚÛÜŨŪŬŮŰŲ", "U"), ("Ŵ", "W"), ("ÝŶŸ", "Y"), ("ŹŻŽ", "Z"),
            ("Æ", "AE"), ("Œ", "OE"), ("Ĳ", "IJ"), ("Þ", "TH"),
        };
        var map = new Dictionary<char, string>();
        foreach (var (letters, written) in groups)
        {
            foreach (var letter in letters)
            {
                map[letter] = written;
            }
        }

        return map;
    }

    /// <summary>
    /// A typed name in MRZ form: upper case, apostrophes dropped, letters with diacritics written plainly (or,
    /// <paramref name="expanded"/>, as Ä = AE, Ö = OE, Ü = UE, Å = AA, Ø = OE), anything other than A to Z (and 0 to 9) as a single '&lt;'.
    /// </summary>
    public static string ToMrz(string name, bool expanded = false)
    {
        var upper = name.Trim().Replace("ß", "SS", StringComparison.Ordinal).ToUpperInvariant();
        var builder = new StringBuilder(upper.Length);
        foreach (var c in upper)
        {
            if (c is '\'' or '\u2019' or '`')
            {
                continue;
            }

            // Digits never appear in a real MRZ name, so a typed digit still mismatches a real chip; kept for synthetic data.
            if (c is >= 'A' and <= 'Z' or >= '0' and <= '9')
            {
                builder.Append(c);
            }
            else if (expanded && Expanded.TryGetValue(c, out var written))
            {
                builder.Append(written);
            }
            else if (Plain.TryGetValue(c, out var plain))
            {
                builder.Append(plain);
            }
            else
            {
                builder.Append('<');
            }
        }

        return string.Join('<', builder.ToString().Split('<', StringSplitOptions.RemoveEmptyEntries));
    }
}
