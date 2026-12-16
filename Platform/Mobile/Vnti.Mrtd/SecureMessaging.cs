namespace Vnti.Mrtd;

/// <summary>
/// ISO/IEC 7816-4 secure messaging as profiled by Doc 9303 Part 11, section 9.8: command data encrypted in
/// DO'87 (DO'85 for odd instructions), Le in DO'97, status in DO'99, an 8-byte checksum in DO'8E over the
/// padded send sequence counter, header and data objects. The counter is incremented before every command
/// and every response. 3DES uses a zero IV; AES uses IV = E(KSenc, SSC). One class serves both ends, so the
/// simulated chip runs the same code paths in reverse.
/// </summary>
public sealed class SecureMessaging
{
    private readonly SmCipher cipher;
    private readonly byte[] encKey;
    private readonly byte[] macKey;
    private readonly byte[] ssc;

    internal SecureMessaging(SmCipher cipher, byte[] encKey, byte[] macKey, ReadOnlySpan<byte> initialSsc)
    {
        this.cipher = cipher;
        this.encKey = encKey;
        this.macKey = macKey;
        ssc = new byte[Primitives.BlockSize(cipher)];
        initialSsc.CopyTo(ssc.AsSpan(ssc.Length - initialSsc.Length));
    }

    public SmCipher Cipher => cipher;

    /// <summary>Reader side: protects a plain command.</summary>
    public CommandApdu WrapCommand(CommandApdu command)
    {
        Increment();
        var odd = (command.Ins & 1) == 1;
        var header = new byte[] { (byte)(command.Cla | 0x0C), command.Ins, command.P1, command.P2 };
        var dataObject = command.Nc > 0 ? EncryptedObject(command.Data!, odd) : [];
        var leObject = command.Ne > 0 ? Tlv.Wrap(0x97, command.Ne > 256 ? [(byte)(command.Ne >> 8), (byte)command.Ne] : [(byte)command.Ne]) : [];
        var macInput = Primitives.Pad([.. ssc, .. Primitives.Pad(header, ssc.Length), .. dataObject, .. leObject], ssc.Length);
        var checksum = Tlv.Wrap(0x8E, Primitives.Mac(cipher, macKey, macInput, padInput: false));
        byte[] body = [.. dataObject, .. leObject, .. checksum];
        var extended = command.Ne > 256 || body.Length > 255;
        return new(header[0], header[1], header[2], header[3], body, extended ? 65536 : 256);
    }

    /// <summary>Reader side: checks and decrypts a protected response, returning the plain response.</summary>
    public ResponseApdu UnwrapResponse(ResponseApdu response)
    {
        Increment();
        if (response.Data.Length == 0)
        {
            throw new ChipException("the chip answered without secure messaging", response.Sw);
        }

        byte[]? plain = null;
        ushort? sw = null;
        byte[]? checksum = null;
        var macEnd = 0;
        var offset = 0;
        while (offset < response.Data.Length)
        {
            var (tag, valueOffset, length, next) = Tlv.Read(response.Data, offset);
            var value = response.Data.AsSpan(valueOffset, length);
            switch (tag)
            {
                case 0x87:
                    plain = Decrypt(value[1..]);
                    break;
                case 0x85:
                    plain = Decrypt(value);
                    break;
                case 0x99:
                    sw = (ushort)((value[0] << 8) | value[1]);
                    break;
                case 0x8E:
                    checksum = value.ToArray();
                    macEnd = offset;
                    break;
                default:
                    throw new ChipException($"unexpected data object {tag:X2} in a protected response");
            }

            offset = next;
        }

        if (checksum is null)
        {
            throw new ChipException("the protected response has no checksum", response.Sw);
        }

        var expected = Primitives.Mac(cipher, macKey, Primitives.Pad([.. ssc, .. response.Data.AsSpan(0, macEnd)], ssc.Length), padInput: false);
        if (!System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(expected, checksum))
        {
            throw new ChipException("the response checksum is wrong: secure messaging lost");
        }

        return new(plain ?? [], sw ?? response.Sw);
    }

    /// <summary>Chip side: checks and decrypts a protected command.</summary>
    public CommandApdu UnwrapCommand(CommandApdu protectedCommand)
    {
        Increment();
        var header = new byte[] { protectedCommand.Cla, protectedCommand.Ins, protectedCommand.P1, protectedCommand.P2 };
        var data = protectedCommand.Data ?? [];
        byte[]? plain = null;
        var ne = 0;
        byte[]? checksum = null;
        var macEnd = 0;
        var offset = 0;
        while (offset < data.Length)
        {
            var (tag, valueOffset, length, next) = Tlv.Read(data, offset);
            var value = data.AsSpan(valueOffset, length);
            switch (tag)
            {
                case 0x87:
                    plain = Decrypt(value[1..]);
                    break;
                case 0x85:
                    plain = Decrypt(value);
                    break;
                case 0x97:
                    ne = DecodeLe(value);
                    break;
                case 0x8E:
                    checksum = value.ToArray();
                    macEnd = offset;
                    break;
                default:
                    throw new ChipException($"unexpected data object {tag:X2} in a protected command");
            }

            offset = next;
        }

        var expected = Primitives.Mac(cipher, macKey, Primitives.Pad([.. ssc, .. Primitives.Pad(header, ssc.Length), .. data.AsSpan(0, macEnd)], ssc.Length), padInput: false);
        if (checksum is null || !System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(expected, checksum))
        {
            throw new ChipException("command checksum wrong", 0x6988);
        }

        return new((byte)(protectedCommand.Cla & ~0x0C), protectedCommand.Ins, protectedCommand.P1, protectedCommand.P2, plain, ne);
    }

    /// <summary>Chip side: protects a plain response to a command with instruction <paramref name="ins"/>.</summary>
    public ResponseApdu WrapResponse(ResponseApdu response, byte ins)
    {
        Increment();
        var dataObject = response.Data.Length > 0 ? EncryptedObject(response.Data, (ins & 1) == 1) : [];
        var swObject = Tlv.Wrap(0x99, [(byte)(response.Sw >> 8), (byte)response.Sw]);
        var macInput = Primitives.Pad([.. ssc, .. dataObject, .. swObject], ssc.Length);
        var checksum = Tlv.Wrap(0x8E, Primitives.Mac(cipher, macKey, macInput, padInput: false));
        return new([.. dataObject, .. swObject, .. checksum], response.Sw);
    }

    private static int DecodeLe(ReadOnlySpan<byte> value)
    {
        if (value.Length == 1)
        {
            return value[0] == 0 ? 256 : value[0];
        }

        var le = (value[0] << 8) | value[1];
        return le == 0 ? 65536 : le;
    }

    private byte[] EncryptedObject(byte[] plain, bool odd)
    {
        var encrypted = Primitives.EncryptCbc(cipher, encKey, Iv(), Primitives.Pad(plain, ssc.Length));
        return odd ? Tlv.Wrap(0x85, encrypted) : Tlv.Wrap(0x87, [0x01, .. encrypted]);
    }

    private byte[] Decrypt(ReadOnlySpan<byte> encrypted) => Primitives.Unpad(Primitives.DecryptCbc(cipher, encKey, Iv(), encrypted));

    private byte[] Iv() => cipher == SmCipher.TripleDes ? new byte[8] : Primitives.EncryptEcb(cipher, encKey, ssc);

    private void Increment()
    {
        for (var i = ssc.Length - 1; i >= 0; i--)
        {
            if (++ssc[i] != 0)
            {
                break;
            }
        }
    }
}
