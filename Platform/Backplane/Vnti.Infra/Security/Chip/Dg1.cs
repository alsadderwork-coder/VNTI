using System.Text;

namespace Vnti.Infra.Security.Chip;

/// <summary>
/// Reads the MRZ from DG1 (ICAO Doc 9303 Part 10: tag '61' containing tag '5F1F') and the document
/// number from a TD3 (passport) or TD1 (identity card) MRZ. TD3: line 2, characters 1 to 9, '&lt;' as filler. A number longer
/// than nine characters keeps its first nine there, '&lt;' in the check digit position, and the rest
/// in the optional data element followed by its check digit (Doc 9303 Part 4).
/// </summary>
public static class Dg1
{
    public static string? DocumentNumber(ReadOnlySpan<byte> dg1)
    {
        var mrz = Mrz(dg1);
        if (mrz is { Length: 90 })
        {
            return Td1DocumentNumber(mrz);
        }

        if (mrz is not { Length: 88 })
        {
            return null;
        }

        var principal = mrz.Substring(44, 9);
        if (mrz[53] == '<' && !principal.Contains('<', StringComparison.Ordinal))
        {
            var optional = mrz.Substring(72, 14).TrimEnd('<');
            return optional.Length > 1 ? principal + optional[..^1] : principal;
        }

        return principal.TrimEnd('<');
    }

    /// <summary>TD1 (identity card, ADR-033 R1): line 1 characters 6 to 14, continued in the first optional data element when longer (Doc 9303 Part 5).</summary>
    private static string Td1DocumentNumber(string mrz)
    {
        var principal = mrz.Substring(5, 9);
        if (mrz[14] == '<' && !principal.Contains('<', StringComparison.Ordinal))
        {
            var optional = mrz.Substring(15, 15);
            var rest = optional.Contains('<', StringComparison.Ordinal) ? optional[..optional.IndexOf('<', StringComparison.Ordinal)] : optional;
            return rest.Length > 1 ? principal + rest[..^1] : principal;
        }

        return principal.TrimEnd('<');
    }

    public static string? Mrz(ReadOnlySpan<byte> dg1)
    {
        if (dg1.Length < 2 || dg1[0] != 0x61 || !TryLength(dg1[1..], out var outerLength, out var used))
        {
            return null;
        }

        var inner = dg1[(1 + used)..];
        if (inner.Length < outerLength || inner.Length < 3 || inner[0] != 0x5F || inner[1] != 0x1F || !TryLength(inner[2..], out var length, out var lengthBytes))
        {
            return null;
        }

        var value = inner[(2 + lengthBytes)..];
        return value.Length < length ? null : Encoding.ASCII.GetString(value[..length]);
    }

    /// <summary>Encodes an MRZ as DG1. Used by tests and the pilot simulator.</summary>
    public static byte[] Encode(string mrz)
    {
        var value = Encoding.ASCII.GetBytes(mrz);
        var inner = new List<byte> { 0x5F, 0x1F };
        inner.AddRange(Length(value.Length));
        inner.AddRange(value);
        var outer = new List<byte> { 0x61 };
        outer.AddRange(Length(inner.Count));
        outer.AddRange(inner);
        return [.. outer];
    }

    private static byte[] Length(int length) => length switch
    {
        < 0x80 => [(byte)length],
        < 0x100 => [0x81, (byte)length],
        _ => [0x82, (byte)(length >> 8), (byte)length],
    };

    private static bool TryLength(ReadOnlySpan<byte> data, out int length, out int used)
    {
        length = 0;
        used = 0;
        if (data.IsEmpty)
        {
            return false;
        }

        if (data[0] < 0x80)
        {
            length = data[0];
            used = 1;
            return true;
        }

        var count = data[0] & 0x7F;
        if (count is 0 or > 2 || data.Length < 1 + count)
        {
            return false;
        }

        for (var i = 1; i <= count; i++)
        {
            length = (length << 8) | data[i];
        }

        used = 1 + count;
        return true;
    }
}
