using System.Formats.Asn1;
using System.Numerics;
using System.Security.Cryptography;

namespace Vnti.Mrtd;

/// <summary>
/// A public key from DG14 (Chip Authentication) or DG15 (Active Authentication): an X.509 SubjectPublicKeyInfo
/// with an RSA key, or an EC key over named or explicit prime-curve domain parameters (Doc 9303 Part 11, 9.2).
/// </summary>
public sealed class ChipPublicKey
{
    private const string RsaOid = "1.2.840.113549.1.1.1";
    private const string EcPublicKeyOid = "1.2.840.10045.2.1";
    private const string PrimeFieldOid = "1.2.840.10045.1.1";

    private static readonly Dictionary<string, int> NamedCurves = new(StringComparer.Ordinal)
    {
        ["1.2.840.10045.3.1.1"] = 8,
        ["1.3.36.3.3.2.8.1.1.3"] = 9,
        ["1.3.132.0.33"] = 10,
        ["1.3.36.3.3.2.8.1.1.5"] = 11,
        ["1.2.840.10045.3.1.7"] = 12,
        ["1.3.36.3.3.2.8.1.1.7"] = 13,
        ["1.3.36.3.3.2.8.1.1.9"] = 14,
        ["1.3.132.0.34"] = 15,
        ["1.3.36.3.3.2.8.1.1.11"] = 16,
        ["1.3.36.3.3.2.8.1.1.13"] = 17,
        ["1.3.132.0.35"] = 18,
    };

    private ChipPublicKey(string algorithm)
    {
        Algorithm = algorithm;
    }

    /// <summary>"RSA" or "EC".</summary>
    public string Algorithm { get; }

    internal BigInteger Modulus { get; private init; }

    internal BigInteger Exponent { get; private init; }

    internal EcCurve? Curve { get; private init; }

    internal EcPoint Point { get; private init; }

    /// <summary>Size of the RSA modulus or of the curve's field, in bits.</summary>
    public int Bits => Curve is { } c ? (int)c.P.GetBitLength() : (int)Modulus.GetBitLength();

    /// <summary>Reads a SubjectPublicKeyInfo (the content of DG15, or the key in a ChipAuthenticationPublicKeyInfo).</summary>
    public static ChipPublicKey Parse(ReadOnlyMemory<byte> subjectPublicKeyInfo)
    {
        try
        {
            var spki = new AsnReader(subjectPublicKeyInfo, AsnEncodingRules.BER).ReadSequence();
            var algorithm = spki.ReadSequence();
            var oid = algorithm.ReadObjectIdentifier();
            var keyBits = spki.ReadBitString(out _);
            if (oid == RsaOid)
            {
                var rsa = new AsnReader(keyBits, AsnEncodingRules.BER).ReadSequence();
                return new ChipPublicKey("RSA") { Modulus = rsa.ReadInteger(), Exponent = rsa.ReadInteger() };
            }

            // id-ecPublicKey, or a PACE/CA public key OID (id-PK-ECDH) with the same EC parameters.
            var curve = algorithm.HasData ? ReadCurve(algorithm) : null;
            if (curve is null)
            {
                throw new ChipException($"unsupported public key algorithm {oid}");
            }

            return new ChipPublicKey("EC") { Curve = curve, Point = curve.Decode(keyBits) };
        }
        catch (Exception e) when (e is AsnContentException or ArgumentException or InvalidOperationException)
        {
            throw new ChipException("the chip's public key could not be read", e);
        }
    }

    /// <summary>DG15 is tag 6F around the SubjectPublicKeyInfo of the Active Authentication key.</summary>
    public static ChipPublicKey FromDg15(ReadOnlySpan<byte> dg15) => Parse(Tlv.Unwrap(dg15, 0x6F));

    private static EcCurve? ReadCurve(AsnReader algorithm)
    {
        var tag = algorithm.PeekTag();
        if (tag.HasSameClassAndValue(Asn1Tag.ObjectIdentifier))
        {
            var named = algorithm.ReadObjectIdentifier();
            return NamedCurves.TryGetValue(named, out var id) ? StandardizedCurves.For(id) : null;
        }

        var parameters = algorithm.ReadSequence();
        parameters.ReadInteger();
        var field = parameters.ReadSequence();
        if (field.ReadObjectIdentifier() != PrimeFieldOid)
        {
            return null;
        }

        var p = field.ReadInteger();
        var curve = parameters.ReadSequence();
        var a = new BigInteger(curve.ReadOctetString(), isUnsigned: true, isBigEndian: true);
        var b = new BigInteger(curve.ReadOctetString(), isUnsigned: true, isBigEndian: true);
        var basePoint = parameters.ReadOctetString();
        var n = parameters.ReadInteger();
        var h = parameters.HasData ? (int)parameters.ReadInteger() : 1;
        var fieldLength = p.GetByteCount(isUnsigned: true);
        if (basePoint.Length != 1 + (2 * fieldLength) || basePoint[0] != 0x04)
        {
            return null;
        }

        var g = new EcPoint(
            new BigInteger(basePoint.AsSpan(1, fieldLength), isUnsigned: true, isBigEndian: true),
            new BigInteger(basePoint.AsSpan(1 + fieldLength, fieldLength), isUnsigned: true, isBigEndian: true));
        return new EcCurve(p, a, b, g, n, h);
    }
}

/// <summary>A ChipAuthenticationInfo with the public key it names (DG14).</summary>
public sealed record ChipAuthenticationOption(string Protocol, int Version, int? KeyId, ChipPublicKey Key)
{
    public SmCipher? Cipher => ChipAuthenticity.CaCipherFor(Protocol);
}

/// <summary>What DG14 offers: Chip Authentication options and the Active Authentication signature algorithm (for ECDSA keys).</summary>
public sealed record ChipSecurityInfos(IReadOnlyList<ChipAuthenticationOption> ChipAuthentication, string? ActiveAuthenticationAlgorithm)
{
    /// <summary>Reads DG14 (tag 6E around a SET OF SecurityInfo); unknown SecurityInfos are skipped.</summary>
    public static ChipSecurityInfos FromDg14(ReadOnlySpan<byte> dg14)
    {
        var protocols = new List<(string Oid, int Version, int? KeyId)>();
        var keys = new List<(int? KeyId, ChipPublicKey Key)>();
        string? aa = null;
        try
        {
            var set = new AsnReader(Tlv.Unwrap(dg14, 0x6E), AsnEncodingRules.BER).ReadSetOf(skipSortOrderValidation: true);
            while (set.HasData)
            {
                var info = set.ReadSequence();
                var oid = info.ReadObjectIdentifier();
                if (oid.StartsWith(ChipAuthenticity.CaPrefix, StringComparison.Ordinal))
                {
                    var version = (int)info.ReadInteger();
                    protocols.Add((oid, version, info.HasData ? (int)info.ReadInteger() : null));
                }
                else if (oid == ChipAuthenticity.PkEcdh)
                {
                    var key = ChipPublicKey.Parse(info.ReadEncodedValue());
                    keys.Add((info.HasData ? (int)info.ReadInteger() : null, key));
                }
                else if (oid == ChipAuthenticity.ActiveAuthenticationOid)
                {
                    info.ReadInteger();
                    aa = info.HasData ? info.ReadObjectIdentifier() : null;
                }
            }
        }
        catch (AsnContentException e)
        {
            throw new ChipException("DG14 could not be read", e);
        }

        var options = protocols
            .Where(p => ChipAuthenticity.CaCipherFor(p.Oid) is not null)
            .Select(p => (p, key: keys.FirstOrDefault(k => k.KeyId == p.KeyId || p.KeyId is null).Key))
            .Where(x => x.key is { Algorithm: "EC" })
            .Select(x => new ChipAuthenticationOption(x.p.Oid, x.p.Version, x.p.KeyId, x.key))
            .ToList();
        return new ChipSecurityInfos(options, aa);
    }
}

/// <summary>What the terminal (the home service) asks the phone to send to the chip for Chip Authentication.</summary>
public sealed record ChipAuthenticationChallenge(string Protocol, int? KeyId, byte[] EphemeralPublicKey, byte[] ProtectedCommand);

/// <summary>
/// Chip authenticity checks that show the chip is not a copy (Doc 9303 Part 11, section 6): Active Authentication
/// (the chip signs a terminal challenge with the private key whose public key is in DG15) and Chip Authentication
/// (key agreement with the static key in DG14; only the genuine chip can then answer under the new session keys).
/// The checking side is the terminal, here the home service: the challenge, the ephemeral key and the protected
/// command come from it, and it alone verifies the answers, so the phone only relays them. DG14 and DG15 must be
/// covered by Passive Authentication first, or a copied chip could bring its own keys.
/// </summary>
public static class ChipAuthenticity
{
    public const string ActiveAuthenticationOid = "2.23.136.1.1.5";
    internal const string CaPrefix = "0.4.0.127.0.7.2.2.3.";
    public const string PkEcdh = "0.4.0.127.0.7.2.2.1.2";
    public const string CaEcdh3Des = "0.4.0.127.0.7.2.2.3.2.1";
    public const string CaEcdhAes128 = "0.4.0.127.0.7.2.2.3.2.2";
    public const string CaEcdhAes192 = "0.4.0.127.0.7.2.2.3.2.3";
    public const string CaEcdhAes256 = "0.4.0.127.0.7.2.2.3.2.4";

    /// <summary>BSI TR-03111 ecdsa-plain-signatures.</summary>
    private const string EcdsaPlain = "0.4.0.127.0.7.1.1.4.1.";

    /// <summary>Active Authentication challenge length (RND.IFD, 8 bytes).</summary>
    public const int ChallengeLength = 8;

    public static SmCipher? CaCipherFor(string protocol) => protocol switch
    {
        CaEcdh3Des => SmCipher.TripleDes,
        CaEcdhAes128 => SmCipher.Aes128,
        CaEcdhAes192 => SmCipher.Aes192,
        CaEcdhAes256 => SmCipher.Aes256,
        _ => null,
    };

    /// <summary>INTERNAL AUTHENTICATE with the terminal's challenge.</summary>
    public static CommandApdu ActiveAuthenticationCommand(byte[] challenge) => new(0x00, 0x88, 0x00, 0x00, challenge, 256);

    /// <summary>
    /// Verifies an Active Authentication signature. RSA: ISO/IEC 9796-2 digital signature scheme 1 with partial message
    /// recovery, the hash named by the trailer. ECDSA: plain r||s (BSI TR-03111) with the hash named in DG14.
    /// </summary>
    public static bool VerifyActiveAuthentication(ChipPublicKey key, string? signatureAlgorithm, ReadOnlySpan<byte> challenge, ReadOnlySpan<byte> signature, out string detail)
    {
        if (key.Algorithm == "RSA")
        {
            return VerifyIso9796(key, challenge, signature, out detail);
        }

        var hash = signatureAlgorithm is { } oid && oid.StartsWith(EcdsaPlain, StringComparison.Ordinal) ? oid[EcdsaPlain.Length..] switch
        {
            "1" => HashAlgorithmName.SHA1,
            "3" => HashAlgorithmName.SHA256,
            "4" => HashAlgorithmName.SHA384,
            "5" => HashAlgorithmName.SHA512,
            _ => default,
        } : default;
        if (hash == default)
        {
            detail = "DG14 names no supported ECDSA signature algorithm for Active Authentication";
            return false;
        }

        var ok = VerifyEcdsa(key.Curve!, key.Point, Hash(hash, challenge), signature);
        detail = ok ? $"ECDSA {hash.Name} ({key.Bits} bits)" : "the ECDSA signature does not verify";
        return ok;
    }

    /// <summary>
    /// Terminal side: an ephemeral key on the chip's curve, the shared secret K = x(sk * PK_chip) and one command
    /// protected with the session keys derived from K. Only the chip that holds the DG14 private key can answer it.
    /// </summary>
    public static (ChipAuthenticationChallenge Challenge, byte[] Secret) Prepare(ChipAuthenticationOption option)
    {
        var cipher = option.Cipher ?? throw new ChipException($"unsupported Chip Authentication protocol {option.Protocol}");
        var curve = option.Key.Curve!;
        var ephemeral = curve.RandomScalar();
        var shared = curve.Multiply(ephemeral, option.Key.Point);
        var secret = curve.Fixed(shared.X);
        var command = Session(cipher, secret).WrapCommand(ProbeCommand).Encode();
        return (new ChipAuthenticationChallenge(option.Protocol, option.KeyId, curve.Encode(curve.Multiply(ephemeral, curve.G)), command), secret);
    }

    /// <summary>Terminal side: true when the chip's answer to the protected command carries a valid checksum under K.</summary>
    public static bool VerifyChipAuthentication(SmCipher cipher, byte[] secret, byte[] response, out string detail)
    {
        try
        {
            var session = Session(cipher, secret);
            session.WrapCommand(ProbeCommand);
            var plain = session.UnwrapResponse(ResponseApdu.Parse(response));
            var ok = plain.IsSuccess;
            detail = ok ? $"Chip Authentication ({cipher})" : $"the chip refused the command (status {plain.Sw:X4})";
            return ok;
        }
        catch (ChipException e)
        {
            detail = e.Message;
            return false;
        }
    }

    /// <summary>Reader side: the commands that start Chip Authentication with the terminal's ephemeral key.</summary>
    public static IReadOnlyList<CommandApdu> ReaderCommands(ChipAuthenticationChallenge challenge)
    {
        byte[] keyReference = challenge.KeyId is { } id ? Tlv.Wrap(0x84, KeyIdBytes(id)) : [];
        if (CaCipherFor(challenge.Protocol) == SmCipher.TripleDes)
        {
            // MSE:Set KAT (Doc 9303 Part 11, 6.2.4.1).
            return [new CommandApdu(0x00, 0x22, 0x41, 0xA6, [.. Tlv.Wrap(0x91, challenge.EphemeralPublicKey), .. keyReference])];
        }

        // MSE:Set AT, then GENERAL AUTHENTICATE with the ephemeral public key (6.2.4.2).
        return
        [
            new CommandApdu(0x00, 0x22, 0x41, 0xA4, [.. Tlv.Wrap(0x80, PaceProtocols.OidContent(challenge.Protocol)), .. keyReference]),
            new CommandApdu(0x00, 0x86, 0x00, 0x00, Tlv.Wrap(0x7C, Tlv.Wrap(0x80, challenge.EphemeralPublicKey)), 256),
        ];
    }

    /// <summary>The command the terminal protects under the new keys: SELECT EF.COM, no response data.</summary>
    internal static readonly CommandApdu ProbeCommand = new(0x00, 0xA4, 0x02, 0x0C, [0x01, 0x1E]);

    internal static SecureMessaging Session(SmCipher cipher, byte[] secret) =>
        new(cipher, Primitives.DeriveKey(secret, Primitives.EncCounter, cipher), Primitives.DeriveKey(secret, Primitives.MacCounter, cipher), []);

    internal static byte[] KeyIdBytes(int id) => new BigInteger(id).ToByteArray(isUnsigned: true, isBigEndian: true);

#pragma warning disable CA5350 // Doc 9303 allows SHA-1 for Active Authentication on existing passports; never used for VNTI's own signatures.
    private static byte[] Hash(HashAlgorithmName name, ReadOnlySpan<byte> data) => name.Name switch
    {
        "SHA1" => SHA1.HashData(data),
        "SHA256" => SHA256.HashData(data),
        "SHA384" => SHA384.HashData(data),
        _ => SHA512.HashData(data),
    };
#pragma warning restore CA5350

    internal static bool VerifyEcdsa(EcCurve curve, EcPoint q, byte[] hash, ReadOnlySpan<byte> signature)
    {
        if (signature.Length % 2 != 0 || signature.Length == 0)
        {
            return false;
        }

        var half = signature.Length / 2;
        var r = new BigInteger(signature[..half], isUnsigned: true, isBigEndian: true);
        var s = new BigInteger(signature[half..], isUnsigned: true, isBigEndian: true);
        var n = curve.N;
        if (r <= 0 || r >= n || s <= 0 || s >= n)
        {
            return false;
        }

        var e = new BigInteger(hash, isUnsigned: true, isBigEndian: true);
        var excess = (hash.Length * 8) - (int)n.GetBitLength();
        if (excess > 0)
        {
            e >>= excess;
        }

        var w = BigInteger.ModPow(s, n - 2, n);
        var u1 = e * w % n;
        var u2 = r * w % n;
        var point = curve.Add(curve.Multiply(u1, curve.G), curve.Multiply(u2, q));
        return !point.IsInfinity && BigInteger.Remainder(point.X, n) == r;
    }

    private static bool VerifyIso9796(ChipPublicKey key, ReadOnlySpan<byte> challenge, ReadOnlySpan<byte> signature, out string detail)
    {
        var n = key.Modulus;
        var k = n.GetByteCount(isUnsigned: true);
        var s = new BigInteger(signature, isUnsigned: true, isBigEndian: true);
        if (s.IsZero || s >= n)
        {
            detail = "the RSA signature is out of range";
            return false;
        }

        var m = BigInteger.ModPow(s, key.Exponent, n);
        if ((m & 0x0F) != 0x0C)
        {
            m = n - m;
        }

        var bytes = new byte[k];
        var raw = m.ToByteArray(isUnsigned: true, isBigEndian: true);
        if (raw.Length > k)
        {
            detail = "the RSA message representative is too long";
            return false;
        }

        raw.CopyTo(bytes, k - raw.Length);
        int trailer;
        HashAlgorithmName hash;
        if (bytes[^1] == 0xBC)
        {
            trailer = 1;
            hash = HashAlgorithmName.SHA1;
        }
        else if (bytes[^1] == 0xCC)
        {
            trailer = 2;
            hash = bytes[^2] switch
            {
                0x33 => HashAlgorithmName.SHA1,
                0x34 => HashAlgorithmName.SHA256,
                0x35 => HashAlgorithmName.SHA512,
                0x36 => HashAlgorithmName.SHA384,
                _ => default,
            };
        }
        else
        {
            detail = "the RSA signature has no ISO/IEC 9796-2 trailer";
            return false;
        }

        if (hash == default)
        {
            detail = "the RSA signature names an unsupported hash";
            return false;
        }

        var hashLength = Hash(hash, []).Length;
        var start = Array.FindIndex(bytes, b => b != 0);
        if (start < 0 || (bytes[start] & 0xF0) != 0x60 || ((bytes[start] & 0x0F) != 0x0A && (bytes[start] & 0x0F) != 0x0B))
        {
            detail = "the RSA signature has no ISO/IEC 9796-2 scheme 1 header";
            return false;
        }

        var m1 = bytes.AsSpan(start + 1, bytes.Length - start - 1 - hashLength - trailer);
        var digest = bytes.AsSpan(bytes.Length - trailer - hashLength, hashLength);
        var expected = Hash(hash, [.. m1, .. challenge]);
        var ok = CryptographicOperations.FixedTimeEquals(expected, digest);
        detail = ok ? $"RSA ISO/IEC 9796-2 {hash.Name} ({key.Bits} bits)" : "the RSA signature does not verify";
        return ok;
    }
}
