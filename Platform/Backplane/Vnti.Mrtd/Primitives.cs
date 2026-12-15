using System.Security.Cryptography;

namespace Vnti.Mrtd;

/// <summary>The session cipher family agreed by BAC (always 3DES) or named by the PACE protocol OID.</summary>
public enum SmCipher
{
    TripleDes,
    Aes128,
    Aes192,
    Aes256,
}

/// <summary>
/// Cryptographic building blocks fixed by ICAO Doc 9303 Part 11 (sections 9.7 and 9.8): the key derivation
/// function, ISO/IEC 9797-1 padding method 2, the ISO/IEC 9797-1 MAC algorithm 3 ("retail MAC") for 3DES and
/// AES-CMAC (NIST SP 800-38B, RFC 4493) for AES. SHA-1, DES and 3DES are mandated by the specification for
/// existing passports; they are used only for chip access, never for VNTI's own signatures.
/// </summary>
#pragma warning disable CA5350, CA5351 // Doc 9303 mandates SHA-1, DES and 3DES for chip access.
internal static class Primitives
{
    public const int EncCounter = 1;
    public const int MacCounter = 2;
    public const int PaceCounter = 3;

    public static int BlockSize(SmCipher cipher) => cipher == SmCipher.TripleDes ? 8 : 16;

    /// <summary>KDF(K, c) = H(K || c) with c a 32-bit big-endian counter; SHA-1 for 3DES and AES-128, SHA-256 otherwise.</summary>
    public static byte[] DeriveKey(ReadOnlySpan<byte> secret, int counter, SmCipher cipher)
    {
        var input = new byte[secret.Length + 4];
        secret.CopyTo(input);
        input[^1] = (byte)counter;
        return cipher switch
        {
            SmCipher.TripleDes => SHA1.HashData(input)[..16],
            SmCipher.Aes128 => SHA1.HashData(input)[..16],
            SmCipher.Aes192 => SHA256.HashData(input)[..24],
            _ => SHA256.HashData(input),
        };
    }

    public static byte[] Sha1(ReadOnlySpan<byte> data) => SHA1.HashData(data);

    /// <summary>ISO/IEC 9797-1 padding method 2: 0x80 then zeros to a whole block (always at least one byte).</summary>
    public static byte[] Pad(ReadOnlySpan<byte> data, int blockSize)
    {
        var padded = new byte[(data.Length / blockSize + 1) * blockSize];
        data.CopyTo(padded);
        padded[data.Length] = 0x80;
        return padded;
    }

    public static byte[] Unpad(ReadOnlySpan<byte> data)
    {
        var i = data.Length - 1;
        while (i >= 0 && data[i] == 0)
        {
            i--;
        }

        if (i < 0 || data[i] != 0x80)
        {
            throw new ChipException("invalid ISO/IEC 9797-1 padding");
        }

        return data[..i].ToArray();
    }

    public static byte[] EncryptCbc(SmCipher cipher, byte[] key, ReadOnlySpan<byte> iv, ReadOnlySpan<byte> data)
    {
        using var algorithm = Create(cipher, key);
        return algorithm.EncryptCbc(data, iv, PaddingMode.None);
    }

    public static byte[] DecryptCbc(SmCipher cipher, byte[] key, ReadOnlySpan<byte> iv, ReadOnlySpan<byte> data)
    {
        using var algorithm = Create(cipher, key);
        return algorithm.DecryptCbc(data, iv, PaddingMode.None);
    }

    public static byte[] EncryptEcb(SmCipher cipher, byte[] key, ReadOnlySpan<byte> data)
    {
        using var algorithm = Create(cipher, key);
        return algorithm.EncryptEcb(data, PaddingMode.None);
    }

    /// <summary>The 8-byte secure messaging checksum: retail MAC over padded input for 3DES, AES-CMAC truncated to 8 bytes for AES.</summary>
    public static byte[] Mac(SmCipher cipher, byte[] key, ReadOnlySpan<byte> data, bool padInput)
    {
        if (cipher == SmCipher.TripleDes)
        {
            return RetailMac(key, padInput ? Pad(data, 8) : data);
        }

        // AES-CMAC carries its own padding; SM inputs are already padded by the caller where Doc 9303 says so.
        return AesCmac(key, data)[..8];
    }

    /// <summary>ISO/IEC 9797-1 MAC algorithm 3 with DES: CBC-MAC under Ka, then the last block decrypted under Kb and encrypted under Ka.</summary>
    public static byte[] RetailMac(byte[] key16, ReadOnlySpan<byte> paddedData)
    {
        if (paddedData.Length % 8 != 0 || paddedData.Length == 0)
        {
            throw new ArgumentException("retail MAC input must be whole 8-byte blocks", nameof(paddedData));
        }

        using var ka = DES.Create();
        ka.Key = key16[..8];
        using var kb = DES.Create();
        kb.Key = key16[8..16];
        var chained = ka.EncryptCbc(paddedData, new byte[8], PaddingMode.None);
        var last = chained[^8..];
        var decrypted = kb.DecryptEcb(last, PaddingMode.None);
        return ka.EncryptEcb(decrypted, PaddingMode.None);
    }

    /// <summary>AES-CMAC (RFC 4493), full 16-byte tag.</summary>
    public static byte[] AesCmac(byte[] key, ReadOnlySpan<byte> data)
    {
        using var aes = Aes.Create();
        aes.Key = key;
        var l = aes.EncryptEcb(new byte[16], PaddingMode.None);
        var k1 = Double(l);
        var k2 = Double(k1);

        var blocks = Math.Max(1, (data.Length + 15) / 16);
        var complete = data.Length > 0 && data.Length % 16 == 0;
        var last = new byte[16];
        var lastStart = (blocks - 1) * 16;
        if (complete)
        {
            data.Slice(lastStart, 16).CopyTo(last);
            Xor(last, k1);
        }
        else
        {
            var tail = data[lastStart..];
            tail.CopyTo(last);
            last[tail.Length] = 0x80;
            Xor(last, k2);
        }

        var x = new byte[16];
        for (var i = 0; i < blocks - 1; i++)
        {
            Xor(x, data.Slice(i * 16, 16));
            x = aes.EncryptEcb(x, PaddingMode.None);
        }

        Xor(x, last);
        return aes.EncryptEcb(x, PaddingMode.None);

        static byte[] Double(byte[] block)
        {
            var result = new byte[16];
            var carry = 0;
            for (var i = 15; i >= 0; i--)
            {
                result[i] = (byte)((block[i] << 1) | carry);
                carry = block[i] >> 7;
            }

            if ((block[0] & 0x80) != 0)
            {
                result[15] ^= 0x87;
            }

            return result;
        }
    }

    public static void Xor(Span<byte> target, ReadOnlySpan<byte> other)
    {
        for (var i = 0; i < target.Length; i++)
        {
            target[i] ^= other[i];
        }
    }

    private static SymmetricAlgorithm Create(SmCipher cipher, byte[] key)
    {
        SymmetricAlgorithm algorithm = cipher == SmCipher.TripleDes ? TripleDES.Create() : Aes.Create();

        // Two-key 3DES (Ka, Kb) is passed as Ka || Kb || Ka: not every runtime accepts a 16-byte key.
        algorithm.Key = cipher == SmCipher.TripleDes && key.Length == 16 ? [.. key, .. key.AsSpan(0, 8)] : key;
        return algorithm;
    }
}
#pragma warning restore CA5350, CA5351
