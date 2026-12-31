namespace Vnti.Mrtd;

/// <summary>Sends one command APDU to the chip and returns the response APDU (data followed by SW1 SW2).</summary>
public interface IChipTransport
{
    Task<byte[]> TransceiveAsync(byte[] command, CancellationToken cancellationToken);
}

/// <summary>An ISO/IEC 7816-4 command. <see cref="Ne"/> 0 means no Le field; 256 and 65536 encode as 00 and 0000.</summary>
public sealed record CommandApdu(byte Cla, byte Ins, byte P1, byte P2, byte[]? Data = null, int Ne = 0)
{
    public int Nc => Data?.Length ?? 0;

    public byte[] Encode()
    {
        if (Nc > 65535 || Ne < 0 || Ne > 65536)
        {
            throw new InvalidOperationException("APDU lengths out of range");
        }

        var extended = Nc > 255 || Ne > 256;
        var buffer = new List<byte>(4 + Nc + 5) { Cla, Ins, P1, P2 };
        if (Nc > 0)
        {
            if (extended)
            {
                buffer.Add(0);
                buffer.Add((byte)(Nc >> 8));
                buffer.Add((byte)Nc);
            }
            else
            {
                buffer.Add((byte)Nc);
            }

            buffer.AddRange(Data!);
        }

        if (Ne > 0)
        {
            if (extended)
            {
                if (Nc == 0)
                {
                    buffer.Add(0);
                }

                buffer.Add((byte)(Ne == 65536 ? 0 : Ne >> 8));
                buffer.Add((byte)(Ne == 65536 ? 0 : Ne));
            }
            else
            {
                buffer.Add((byte)(Ne == 256 ? 0 : Ne));
            }
        }

        return [.. buffer];
    }

    /// <summary>Parses an encoded command (used by the simulated chip).</summary>
    public static CommandApdu Decode(ReadOnlySpan<byte> apdu)
    {
        if (apdu.Length < 4)
        {
            throw new ArgumentException("an APDU has at least four bytes", nameof(apdu));
        }

        var (cla, ins, p1, p2) = (apdu[0], apdu[1], apdu[2], apdu[3]);
        var body = apdu[4..];
        if (body.Length == 0)
        {
            return new(cla, ins, p1, p2);
        }

        if (body.Length == 1)
        {
            return new(cla, ins, p1, p2, null, body[0] == 0 ? 256 : body[0]);
        }

        if (body[0] == 0 && body.Length >= 3)
        {
            var length = (body[1] << 8) | body[2];
            if (body.Length == 3)
            {
                return new(cla, ins, p1, p2, null, length == 0 ? 65536 : length);
            }

            var data = body.Slice(3, length).ToArray();
            var rest = body[(3 + length)..];
            var ne = 0;
            if (rest.Length == 2)
            {
                var le = (rest[0] << 8) | rest[1];
                ne = le == 0 ? 65536 : le;
            }

            return new(cla, ins, p1, p2, data, ne);
        }

        var nc = body[0];
        var shortData = body.Slice(1, nc).ToArray();
        var shortLe = body.Length > 1 + nc ? body[1 + nc] : -1;
        return new(cla, ins, p1, p2, shortData, shortLe < 0 ? 0 : shortLe == 0 ? 256 : shortLe);
    }
}

public sealed record ResponseApdu(byte[] Data, ushort Sw)
{
    public const ushort Success = 0x9000;

    public bool IsSuccess => Sw == Success;

    public static ResponseApdu Parse(byte[] response)
    {
        if (response.Length < 2)
        {
            throw new ChipException("the chip returned fewer than two bytes", 0);
        }

        return new(response[..^2], (ushort)((response[^2] << 8) | response[^1]));
    }

    public byte[] Encode() => [.. Data, (byte)(Sw >> 8), (byte)Sw];
}

/// <summary>A chip, protocol or secure messaging failure. <see cref="Sw"/> is the status word, 0 when none.</summary>
public sealed class ChipException : Exception
{
    public ChipException()
    {
    }

    public ChipException(string message)
        : base(message)
    {
    }

    public ChipException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public ChipException(string message, ushort sw)
        : base(sw == 0 ? message : $"{message} (SW {sw:X4})")
    {
        Sw = sw;
    }

    public ushort Sw { get; }

    /// <summary>What the holder can do about it, when the chip made that clear.</summary>
    public ChipRefusal Refusal { get; init; }
}

/// <summary>What a chip said no to.</summary>
public enum ChipRefusal
{
    /// <summary>Not clear, or a fault of the connection.</summary>
    None,

    /// <summary>The key made from the passport number, the date of birth and the expiry date. The chip does not say which one is wrong.</summary>
    Details,

    /// <summary>This chip is not that of a passport.</summary>
    NotPassport,
}
