namespace Vnti.Mrtd;

/// <summary>Minimal BER-TLV for the data objects of Doc 9303 and ISO/IEC 7816-4 (tags of one to three bytes).</summary>
internal static class Tlv
{
    public static byte[] Wrap(int tag, ReadOnlySpan<byte> value)
    {
        var output = new List<byte>(value.Length + 6);
        WriteTag(output, tag);
        WriteLength(output, value.Length);
        output.AddRange(value.ToArray());
        return [.. output];
    }

    public static void WriteTag(List<byte> output, int tag)
    {
        if (tag > 0xFFFF)
        {
            output.Add((byte)(tag >> 16));
        }

        if (tag > 0xFF)
        {
            output.Add((byte)(tag >> 8));
        }

        output.Add((byte)tag);
    }

    public static void WriteLength(List<byte> output, int length)
    {
        switch (length)
        {
            case < 0x80:
                output.Add((byte)length);
                break;
            case <= 0xFF:
                output.Add(0x81);
                output.Add((byte)length);
                break;
            case <= 0xFFFF:
                output.Add(0x82);
                output.Add((byte)(length >> 8));
                output.Add((byte)length);
                break;
            default:
                output.Add(0x83);
                output.Add((byte)(length >> 16));
                output.Add((byte)(length >> 8));
                output.Add((byte)length);
                break;
        }
    }

    /// <summary>Reads one TLV at <paramref name="offset"/>; returns the tag, the value range and the offset after it.</summary>
    public static (int Tag, int ValueOffset, int Length, int Next) Read(ReadOnlySpan<byte> data, int offset)
    {
        var i = offset;
        Need(data, i, 1);
        int tag = data[i++];
        if ((tag & 0x1F) == 0x1F)
        {
            do
            {
                Need(data, i, 1);
                tag = (tag << 8) | data[i];
            }
            while ((data[i++] & 0x80) != 0);
        }

        Need(data, i, 1);
        int length = data[i++];
        if (length > 0x80)
        {
            var count = length & 0x7F;
            if (count > 3)
            {
                throw new ChipException("TLV length field too long");
            }

            Need(data, i, count);
            length = 0;
            for (var k = 0; k < count; k++)
            {
                length = (length << 8) | data[i++];
            }
        }
        else if (length == 0x80)
        {
            throw new ChipException("indefinite TLV lengths are not used by Doc 9303");
        }

        Need(data, i, length);
        return (tag, i, length, i + length);
    }

    /// <summary>The value of the first data object with <paramref name="tag"/> at the top level, or null.</summary>
    public static byte[]? Find(ReadOnlySpan<byte> data, int tag)
    {
        var offset = 0;
        while (offset < data.Length)
        {
            var (t, valueOffset, length, next) = Read(data, offset);
            if (t == tag)
            {
                return data.Slice(valueOffset, length).ToArray();
            }

            offset = next;
        }

        return null;
    }

    /// <summary>The value of a data object that must be the whole of <paramref name="data"/>.</summary>
    public static byte[] Unwrap(ReadOnlySpan<byte> data, int tag)
    {
        var (t, valueOffset, length, next) = Read(data, 0);
        if (t != tag || next != data.Length)
        {
            throw new ChipException($"expected data object {tag:X2}, found {t:X2}");
        }

        return data.Slice(valueOffset, length).ToArray();
    }

    /// <summary>Total encoded size of the TLV whose header starts the buffer (used to size a file from its first bytes).</summary>
    public static int EncodedLength(ReadOnlySpan<byte> header)
    {
        var i = 0;
        if ((header[i++] & 0x1F) == 0x1F)
        {
            while ((header[i++] & 0x80) != 0)
            {
            }
        }

        int length = header[i++];
        if (length > 0x80)
        {
            var count = length & 0x7F;
            length = 0;
            for (var k = 0; k < count; k++)
            {
                length = (length << 8) | header[i++];
            }
        }

        return i + length;
    }

    private static void Need(ReadOnlySpan<byte> data, int offset, int count)
    {
        if (offset + count > data.Length)
        {
            throw new ChipException("truncated TLV");
        }
    }
}
