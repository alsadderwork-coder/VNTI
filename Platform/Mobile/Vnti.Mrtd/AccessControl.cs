using System.Formats.Asn1;
using System.Numerics;
using System.Security.Cryptography;

namespace Vnti.Mrtd;

/// <summary>A PACE protocol offered in EF.CardAccess (Doc 9303 Part 11, 9.2.1).</summary>
public sealed record PaceInfo(string Protocol, int Version, int? ParameterId);

/// <summary>The PACE variants this library runs: ECDH generic mapping with 3DES or AES.</summary>
public static class PaceProtocols
{
    public const string EcdhGm3Des = "0.4.0.127.0.7.2.2.4.2.1";
    public const string EcdhGmAes128 = "0.4.0.127.0.7.2.2.4.2.2";
    public const string EcdhGmAes192 = "0.4.0.127.0.7.2.2.4.2.3";
    public const string EcdhGmAes256 = "0.4.0.127.0.7.2.2.4.2.4";

    public static SmCipher? CipherFor(string protocol) => protocol switch
    {
        EcdhGm3Des => SmCipher.TripleDes,
        EcdhGmAes128 => SmCipher.Aes128,
        EcdhGmAes192 => SmCipher.Aes192,
        EcdhGmAes256 => SmCipher.Aes256,
        _ => null,
    };

    /// <summary>Reads the PACEInfo entries of EF.CardAccess (a SET OF SecurityInfo); other SecurityInfos are skipped.</summary>
    public static IReadOnlyList<PaceInfo> ParseCardAccess(ReadOnlyMemory<byte> cardAccess)
    {
        var result = new List<PaceInfo>();
        var set = new AsnReader(cardAccess, AsnEncodingRules.DER).ReadSetOf(skipSortOrderValidation: true);
        while (set.HasData)
        {
            var info = set.ReadSequence();
            var oid = info.ReadObjectIdentifier();
            if (!oid.StartsWith("0.4.0.127.0.7.2.2.4.", StringComparison.Ordinal) || oid.Split('.').Length != 11)
            {
                continue;
            }

            var version = (int)info.ReadInteger();
            int? parameterId = info.HasData && info.PeekTag().HasSameClassAndValue(Asn1Tag.Integer) ? (int)info.ReadInteger() : null;
            result.Add(new PaceInfo(oid, version, parameterId));
        }

        return result;
    }

    public static byte[] EncodeCardAccess(IEnumerable<PaceInfo> infos)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSetOf())
        {
            foreach (var info in infos)
            {
                using (writer.PushSequence())
                {
                    writer.WriteObjectIdentifier(info.Protocol);
                    writer.WriteInteger(info.Version);
                    if (info.ParameterId is { } id)
                    {
                        writer.WriteInteger(id);
                    }
                }
            }
        }

        return writer.Encode();
    }

    /// <summary>The OID value bytes without tag and length, as carried in DO'80 of MSE:Set AT.</summary>
    internal static byte[] OidContent(string oid)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        writer.WriteObjectIdentifier(oid);
        var encoded = writer.Encode();
        return encoded[2..];
    }

    /// <summary>The public key data object 7F49 { 06 OID, 86 point } that the authentication tokens MAC (Doc 9303 Part 11, 4.4.3.4).</summary>
    internal static byte[] PublicKeyDataObject(string oid, byte[] encodedPoint) =>
        Tlv.Wrap(0x7F49, [.. Tlv.Wrap(0x06, OidContent(oid)), .. Tlv.Wrap(0x86, encodedPoint)]);

    internal static byte[] AuthenticationToken(SmCipher cipher, byte[] macKey, string oid, byte[] otherPartyPoint) =>
        Primitives.Mac(cipher, macKey, PublicKeyDataObject(oid, otherPartyPoint), padInput: true);

    /// <summary>Kπ from the MRZ password: KDF(SHA-1(MRZ information), 3).</summary>
    internal static byte[] PasswordKey(MrzKey key, SmCipher cipher) =>
        Primitives.DeriveKey(Primitives.Sha1(Mrz.Ascii(key.Information())), Primitives.PaceCounter, cipher);
}

/// <summary>Basic Access Control (Doc 9303 Part 11, 4.3), reader side. Always 3DES.</summary>
internal static class Bac
{
    public static async Task<SecureMessaging> RunAsync(IChipTransport transport, MrzKey key, CancellationToken cancellationToken)
    {
        var seed = Primitives.Sha1(Mrz.Ascii(key.Information()))[..16];
        var kEnc = Primitives.DeriveKey(seed, Primitives.EncCounter, SmCipher.TripleDes);
        var kMac = Primitives.DeriveKey(seed, Primitives.MacCounter, SmCipher.TripleDes);

        var challenge = await PassportReader.SendAsync(transport, new CommandApdu(0x00, 0x84, 0x00, 0x00, null, 8), cancellationToken);
        if (!challenge.IsSuccess || challenge.Data.Length != 8)
        {
            throw new ChipException("GET CHALLENGE failed", challenge.Sw);
        }

        var rndIcc = challenge.Data;
        var rndIfd = RandomNumberGenerator.GetBytes(8);
        var kIfd = RandomNumberGenerator.GetBytes(16);
        var eIfd = Primitives.EncryptCbc(SmCipher.TripleDes, kEnc, new byte[8], [.. rndIfd, .. rndIcc, .. kIfd]);
        var mIfd = Primitives.Mac(SmCipher.TripleDes, kMac, eIfd, padInput: true);
        var answer = await PassportReader.SendAsync(transport, new CommandApdu(0x00, 0x82, 0x00, 0x00, [.. eIfd, .. mIfd], 40), cancellationToken);
        if (!answer.IsSuccess || answer.Data.Length != 40)
        {
            // 6300 or 6982: the chip refused the key, normally a mistyped MRZ.
            throw new ChipException("the chip refused the access key (check the document number and dates)", answer.Sw) { Refusal = ChipRefusal.Details };
        }

        var eIcc = answer.Data[..32];
        if (!CryptographicOperations.FixedTimeEquals(Primitives.Mac(SmCipher.TripleDes, kMac, eIcc, padInput: true), answer.Data.AsSpan(32)))
        {
            throw new ChipException("the chip's BAC answer has a wrong MAC");
        }

        var r = Primitives.DecryptCbc(SmCipher.TripleDes, kEnc, new byte[8], eIcc);
        if (!r.AsSpan(0, 8).SequenceEqual(rndIcc) || !r.AsSpan(8, 8).SequenceEqual(rndIfd))
        {
            throw new ChipException("the chip's BAC answer does not match the challenge");
        }

        var sessionSeed = new byte[16];
        for (var i = 0; i < 16; i++)
        {
            sessionSeed[i] = (byte)(kIfd[i] ^ r[16 + i]);
        }

        return new SecureMessaging(
            SmCipher.TripleDes,
            Primitives.DeriveKey(sessionSeed, Primitives.EncCounter, SmCipher.TripleDes),
            Primitives.DeriveKey(sessionSeed, Primitives.MacCounter, SmCipher.TripleDes),
            [.. rndIcc.AsSpan(4, 4), .. rndIfd.AsSpan(4, 4)]);
    }
}

/// <summary>PACE with ECDH generic mapping (Doc 9303 Part 11, 4.4), reader side, with the MRZ as password.</summary>
internal static class Pace
{
    public static async Task<SecureMessaging> RunAsync(IChipTransport transport, MrzKey key, PaceInfo info, CancellationToken cancellationToken)
    {
        var cipher = PaceProtocols.CipherFor(info.Protocol) ?? throw new ChipException($"PACE protocol {info.Protocol} is not supported");
        var parameterId = info.ParameterId ?? throw new ChipException("PACE with proprietary domain parameters is not supported");
        var curve = StandardizedCurves.For(parameterId) ?? throw new ChipException($"PACE domain parameter {parameterId} is not supported");

        // MSE:Set AT: protocol OID, password reference 01 (MRZ), and the standardized domain parameter ID.
        byte[] mse = [.. Tlv.Wrap(0x80, PaceProtocols.OidContent(info.Protocol)), .. Tlv.Wrap(0x83, [0x01]), .. Tlv.Wrap(0x84, [(byte)parameterId])];

        var set = await PassportReader.SendAsync(transport, new CommandApdu(0x00, 0x22, 0xC1, 0xA4, mse), cancellationToken);
        if (!set.IsSuccess)
        {
            throw new ChipException("MSE:Set AT for PACE was refused", set.Sw);
        }

        // 1. Encrypted nonce, decrypted with Kπ (zero IV).
        var encryptedNonce = Tlv.Unwrap(await GeneralAuthenticateAsync(transport, [], last: false, cancellationToken), 0x80);
        var nonce = Primitives.DecryptCbc(cipher, PaceProtocols.PasswordKey(key, cipher), new byte[Primitives.BlockSize(cipher)], encryptedNonce);
        var s = new BigInteger(nonce, isUnsigned: true, isBigEndian: true);

        // 2. Generic mapping: H = SK_map * PK_map(chip), G~ = s*G + H.
        var mapPrivate = curve.RandomScalar();
        var mapPublic = curve.Multiply(mapPrivate, curve.G);
        var chipMap = curve.Decode(Tlv.Unwrap(await GeneralAuthenticateAsync(transport, Tlv.Wrap(0x81, curve.Encode(mapPublic)), last: false, cancellationToken), 0x82));
        var h = curve.Multiply(mapPrivate, chipMap);
        var mappedGenerator = curve.Add(curve.Multiply(s, curve.G), h);
        if (mappedGenerator.IsInfinity)
        {
            throw new ChipException("PACE mapping produced the point at infinity");
        }

        var ephemeral = curve.WithGenerator(mappedGenerator);

        // 3. Key agreement on the mapped generator; the chip's key must differ from ours.
        var ephemeralPrivate = ephemeral.RandomScalar();
        var ephemeralPublic = curve.Encode(ephemeral.Multiply(ephemeralPrivate, ephemeral.G));
        var chipPublicEncoded = Tlv.Unwrap(await GeneralAuthenticateAsync(transport, Tlv.Wrap(0x83, ephemeralPublic), last: false, cancellationToken), 0x84);
        var chipPublic = curve.Decode(chipPublicEncoded);
        if (chipPublicEncoded.AsSpan().SequenceEqual(ephemeralPublic))
        {
            throw new ChipException("the chip echoed the reader's ephemeral key");
        }

        var shared = ephemeral.Multiply(ephemeralPrivate, chipPublic);
        if (shared.IsInfinity)
        {
            throw new ChipException("PACE key agreement produced the point at infinity");
        }

        var secret = curve.Fixed(shared.X);
        var kEnc = Primitives.DeriveKey(secret, Primitives.EncCounter, cipher);
        var kMac = Primitives.DeriveKey(secret, Primitives.MacCounter, cipher);

        // 4. Mutual authentication: each token is a MAC over the other party's ephemeral public key.
        var readerToken = PaceProtocols.AuthenticationToken(cipher, kMac, info.Protocol, chipPublicEncoded);
        var answer = await GeneralAuthenticateAsync(transport, Tlv.Wrap(0x85, readerToken), last: true, cancellationToken);
        var chipToken = Tlv.Find(answer, 0x86) ?? throw new ChipException("the chip sent no authentication token");
        if (!CryptographicOperations.FixedTimeEquals(chipToken, PaceProtocols.AuthenticationToken(cipher, kMac, info.Protocol, ephemeralPublic)))
        {
            throw new ChipException("the chip's PACE authentication token is wrong") { Refusal = ChipRefusal.Details };
        }

        return new SecureMessaging(cipher, kEnc, kMac, []);
    }

    private static async Task<byte[]> GeneralAuthenticateAsync(IChipTransport transport, byte[] data, bool last, CancellationToken cancellationToken)
    {
        var response = await PassportReader.SendAsync(transport, new CommandApdu(last ? (byte)0x00 : (byte)0x10, 0x86, 0x00, 0x00, Tlv.Wrap(0x7C, data), 256), cancellationToken);
        if (!response.IsSuccess)
        {
            // 63CX after the token step means a wrong password.
            throw new ChipException("PACE GENERAL AUTHENTICATE failed (check the document number and dates)", response.Sw) { Refusal = last ? ChipRefusal.Details : ChipRefusal.None };
        }

        return Tlv.Unwrap(response.Data, 0x7C);
    }
}
