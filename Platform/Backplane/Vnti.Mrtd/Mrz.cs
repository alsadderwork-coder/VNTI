using System.Globalization;
using System.Text;

namespace Vnti.Mrtd;

/// <summary>
/// The MRZ-derived access key (ICAO Doc 9303 Part 11, 9.7.2): document number, date of birth and date of
/// expiry, each followed by its check digit. Used both as the BAC key seed and as the PACE password.
/// </summary>
public sealed record MrzKey
{
    public MrzKey(string documentNumber, DateOnly dateOfBirth, DateOnly dateOfExpiry)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(documentNumber);
        DocumentNumber = NormaliseDocumentNumber(documentNumber);
        DateOfBirth = dateOfBirth;
        DateOfExpiry = dateOfExpiry;
    }

    public string DocumentNumber { get; }

    public DateOnly DateOfBirth { get; }

    public DateOnly DateOfExpiry { get; }

    /// <summary>The MRZ information: number, check digit, YYMMDD birth, check digit, YYMMDD expiry, check digit.</summary>
    public string Information()
    {
        var dob = DateOfBirth.ToString("yyMMdd", CultureInfo.InvariantCulture);
        var doe = DateOfExpiry.ToString("yyMMdd", CultureInfo.InvariantCulture);
        return $"{DocumentNumber}{Mrz.CheckDigit(DocumentNumber)}{dob}{Mrz.CheckDigit(dob)}{doe}{Mrz.CheckDigit(doe)}";
    }

    /// <summary>Upper case, spaces as fillers, padded with '&lt;' to at least nine characters (Doc 9303 Part 4, 4.2.2.1).</summary>
    private static string NormaliseDocumentNumber(string number)
    {
        var trimmed = number.Trim().ToUpperInvariant().Replace(' ', '<');
        foreach (var c in trimmed)
        {
            if (!Mrz.IsMrzCharacter(c))
            {
                throw new ArgumentException($"'{c}' is not an MRZ character", nameof(number));
            }
        }

        return trimmed.Length >= 9 ? trimmed : trimmed.PadRight(9, '<');
    }
}

/// <summary>The fields of a TD3 (passport) or TD1 (identity card) machine readable zone, as printed or as held in DG1.</summary>
public sealed record MrzData(
    string DocumentCode,
    string IssuingState,
    string Surname,
    string GivenNames,
    string DocumentNumber,
    string Nationality,
    DateOnly DateOfBirth,
    string Sex,
    DateOnly DateOfExpiry,
    string OptionalData,
    bool CheckDigitsValid)
{
    public MrzKey Key() => new(DocumentNumber, DateOfBirth, DateOfExpiry);
}

public static class Mrz
{
    private static readonly int[] Weights = [7, 3, 1];

    public static bool IsMrzCharacter(char c) => c is (>= '0' and <= '9') or (>= 'A' and <= 'Z') or '<';

    /// <summary>Check digit over 7-3-1 weights, A-Z as 10-35 and the filler as 0 (Doc 9303 Part 3, 4.9).</summary>
    public static char CheckDigit(string value)
    {
        var sum = 0;
        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];
            var v = c switch
            {
                >= '0' and <= '9' => c - '0',
                >= 'A' and <= 'Z' => c - 'A' + 10,
                '<' => 0,
                _ => throw new ArgumentException($"'{c}' is not an MRZ character", nameof(value)),
            };
            sum += v * Weights[i % 3];
        }

        return (char)('0' + (sum % 10));
    }

    /// <summary>
    /// Parses the two 44-character lines of a TD3 MRZ (Doc 9303 Part 4, 4.2.2). Years are two digits: a
    /// birth year is placed in the past relative to <paramref name="today"/>, an expiry year within the next
    /// fifty years. Returns null when the text is not a TD3 MRZ.
    /// </summary>
    public static MrzData? ParseTd3(string mrz, DateOnly today)
    {
        var lines = mrz.Replace("\r", string.Empty, StringComparison.Ordinal).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        string first, second;
        if (lines.Length == 2)
        {
            (first, second) = (lines[0], lines[1]);
        }
        else if (lines.Length == 1 && lines[0].Length == 88)
        {
            (first, second) = (lines[0][..44], lines[0][44..]);
        }
        else
        {
            return null;
        }

        if (first.Length != 44 || second.Length != 44 || !first.All(IsMrzCharacter) || !second.All(IsMrzCharacter) || first[0] != 'P')
        {
            return null;
        }

        var names = first[5..].Split("<<", 2);
        var surname = names[0].Replace('<', ' ').Trim();
        var given = names.Length > 1 ? names[1].Replace('<', ' ').Trim() : string.Empty;
        var number = second[..9];
        var dob = second[13..19];
        var doe = second[21..27];
        var optional = second[28..42];
        if (!TryDate(dob, today, past: true, out var birth) || !TryDate(doe, today, past: false, out var expiry))
        {
            return null;
        }

        var composite = second[..10] + second[13..20] + second[21..43];
        var valid = CheckDigit(number) == second[9]
            && CheckDigit(dob) == second[19]
            && CheckDigit(doe) == second[27]
            && (second[42] == '<' ? optional.All(c => c == '<') : CheckDigit(optional) == second[42])
            && CheckDigit(composite) == second[43];

        // A document number longer than nine characters continues in the optional data (Doc 9303 Part 4, note j).
        var fullNumber = number.TrimEnd('<');
        if (second[9] == '<' && optional.Contains('<', StringComparison.Ordinal))
        {
            var rest = optional[..optional.IndexOf('<', StringComparison.Ordinal)];
            if (rest.Length > 1)
            {
                fullNumber = number + rest[..^1];
            }
        }

        return new MrzData(first[..2].TrimEnd('<'), first[2..5], surname, given, fullNumber, second[10..13], birth, second[20..21], expiry, optional.TrimEnd('<'), valid);
    }

    /// <summary>Parses a TD3 (passport) or a TD1 (identity card) MRZ, whichever the text is (ADR-033 R1).</summary>
    public static MrzData? Parse(string mrz, DateOnly today) => ParseTd3(mrz, today) ?? ParseTd1(mrz, today);

    /// <summary>
    /// Parses the three 30-character lines of a TD1 MRZ (Doc 9303 Part 5, 4.2.2): line 1 document code, issuing
    /// state, document number with check digit and optional data; line 2 birth date, sex, expiry date, nationality,
    /// optional data and the composite check digit; line 3 the name. Returns null when the text is not a TD1 MRZ.
    /// </summary>
    public static MrzData? ParseTd1(string mrz, DateOnly today)
    {
        var lines = mrz.Replace("\r", string.Empty, StringComparison.Ordinal).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (lines.Length == 1 && lines[0].Length == 90)
        {
            lines = [lines[0][..30], lines[0][30..60], lines[0][60..]];
        }

        if (lines.Length != 3 || lines.Any(l => l.Length != 30 || !l.All(IsMrzCharacter)) || lines[0][0] is not ('I' or 'A' or 'C'))
        {
            return null;
        }

        var (first, second, third) = (lines[0], lines[1], lines[2]);
        var number = first[5..14];
        var optional1 = first[15..30];
        var dob = second[..6];
        var doe = second[8..14];
        if (!TryDate(dob, today, past: true, out var birth) || !TryDate(doe, today, past: false, out var expiry))
        {
            return null;
        }

        // A document number longer than nine characters continues in the first optional data element, followed by its check digit.
        var fullNumber = number.TrimEnd('<');
        var numberValid = CheckDigit(number) == first[14];
        if (first[14] == '<')
        {
            var rest = optional1.Contains('<', StringComparison.Ordinal) ? optional1[..optional1.IndexOf('<', StringComparison.Ordinal)] : optional1;
            if (rest.Length > 1)
            {
                fullNumber = number + rest[..^1];
                numberValid = CheckDigit(fullNumber) == rest[^1];
            }
        }

        var composite = first[5..30] + second[..7] + second[8..15] + second[18..29];
        var valid = numberValid
            && CheckDigit(dob) == second[6]
            && CheckDigit(doe) == second[14]
            && CheckDigit(composite) == second[29];

        var names = third.Split("<<", 2);
        var surname = names[0].Replace('<', ' ').Trim();
        var given = names.Length > 1 ? names[1].Replace('<', ' ').Trim() : string.Empty;
        var optional = (first[14] == '<' ? string.Empty : optional1.TrimEnd('<')) + second[18..29].TrimEnd('<');
        return new MrzData(first[..2].TrimEnd('<'), first[2..5], surname, given, fullNumber, second[15..18], birth, second[7..8], expiry, optional, valid);
    }

    private static bool TryDate(string yymmdd, DateOnly today, bool past, out DateOnly date)
    {
        date = default;
        if (!int.TryParse(yymmdd.AsSpan(0, 2), NumberStyles.None, CultureInfo.InvariantCulture, out var yy)
            || !int.TryParse(yymmdd.AsSpan(2, 2), NumberStyles.None, CultureInfo.InvariantCulture, out var mm)
            || !int.TryParse(yymmdd.AsSpan(4, 2), NumberStyles.None, CultureInfo.InvariantCulture, out var dd)
            || mm is < 1 or > 12)
        {
            return false;
        }

        var century = today.Year / 100 * 100;
        var year = century + yy;
        if (past && year > today.Year)
        {
            year -= 100;
        }
        else if (!past && year < today.Year - 50)
        {
            year += 100;
        }

        if (dd < 1 || dd > DateTime.DaysInMonth(year, mm))
        {
            return false;
        }

        date = new DateOnly(year, mm, dd);
        return true;
    }

    internal static byte[] Ascii(string value) => Encoding.ASCII.GetBytes(value);
}
