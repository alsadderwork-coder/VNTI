using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Vnti.Infra.Security.Chip;

public sealed record CrlContent(DateTimeOffset ThisUpdate, DateTimeOffset? NextUpdate, IReadOnlyList<string> RevokedSerials);

/// <summary>
/// Reads a CSCA certificate revocation list (RFC 5280 section 5.1) and verifies that the CSCA signed
/// it. Only the revoked serial numbers and the update times are kept. RSA PKCS#1 v1.5 and ECDSA
/// signatures with SHA-256/384/512 are supported; any other algorithm is refused, not ignored.
/// </summary>
public static class CrlReader
{
    private static readonly Dictionary<string, (HashAlgorithmName Hash, bool Ecdsa)> Algorithms = new(StringComparer.Ordinal)
    {
        ["1.2.840.113549.1.1.11"] = (HashAlgorithmName.SHA256, false),
        ["1.2.840.113549.1.1.12"] = (HashAlgorithmName.SHA384, false),
        ["1.2.840.113549.1.1.13"] = (HashAlgorithmName.SHA512, false),
        ["1.2.840.10045.4.3.2"] = (HashAlgorithmName.SHA256, true),
        ["1.2.840.10045.4.3.3"] = (HashAlgorithmName.SHA384, true),
        ["1.2.840.10045.4.3.4"] = (HashAlgorithmName.SHA512, true),
    };

    /// <exception cref="CryptographicException">The CRL is malformed, uses an unsupported algorithm, was not issued by, or not signed by, the CSCA.</exception>
    public static CrlContent ReadAndVerify(ReadOnlyMemory<byte> der, X509Certificate2 csca)
    {
        try
        {
            var outer = new AsnReader(der, AsnEncodingRules.DER).ReadSequence();
            var tbsEncoded = outer.ReadEncodedValue();
            var algorithm = outer.ReadSequence().ReadObjectIdentifier();
            var signature = outer.ReadBitString(out _);

            if (!Algorithms.TryGetValue(algorithm, out var alg))
            {
                throw new CryptographicException($"CRL signature algorithm {algorithm} is not supported");
            }

            var verified = alg.Ecdsa
                ? csca.GetECDsaPublicKey()?.VerifyData(tbsEncoded.Span, signature, alg.Hash, DSASignatureFormat.Rfc3279DerSequence) ?? false
                : csca.GetRSAPublicKey()?.VerifyData(tbsEncoded.Span, signature, alg.Hash, RSASignaturePadding.Pkcs1) ?? false;
            if (!verified)
            {
                throw new CryptographicException("the CRL signature does not verify with the CSCA public key");
            }

            var tbs = new AsnReader(tbsEncoded, AsnEncodingRules.DER).ReadSequence();
            if (tbs.PeekTag().HasSameClassAndValue(Asn1Tag.Integer))
            {
                _ = tbs.ReadInteger();
            }

            _ = tbs.ReadSequence();
            var issuer = tbs.ReadEncodedValue();
            if (!issuer.Span.SequenceEqual(csca.SubjectName.RawData))
            {
                throw new CryptographicException("the CRL issuer is not the CSCA subject");
            }

            var thisUpdate = ReadTime(tbs);
            DateTimeOffset? nextUpdate = tbs.HasData && IsTime(tbs.PeekTag()) ? ReadTime(tbs) : null;
            var revoked = new List<string>();
            if (tbs.HasData && tbs.PeekTag().HasSameClassAndValue(Asn1Tag.Sequence))
            {
                var entries = tbs.ReadSequence();
                while (entries.HasData)
                {
                    var entry = entries.ReadSequence();
                    revoked.Add(SerialHex(entry.ReadIntegerBytes().Span));
                }
            }

            return new CrlContent(thisUpdate, nextUpdate, revoked);
        }
        catch (AsnContentException exception)
        {
            throw new CryptographicException("the CRL is not valid DER", exception);
        }
    }

    /// <summary>Serial number as upper-case hex without leading zero bytes, comparable across sources.</summary>
    public static string SerialHex(ReadOnlySpan<byte> bigEndian)
    {
        var start = 0;
        while (start < bigEndian.Length - 1 && bigEndian[start] == 0)
        {
            start++;
        }

        return Convert.ToHexString(bigEndian[start..]);
    }

    private static bool IsTime(Asn1Tag tag) =>
        tag.HasSameClassAndValue(Asn1Tag.UtcTime) || tag.HasSameClassAndValue(Asn1Tag.GeneralizedTime);

    private static DateTimeOffset ReadTime(AsnReader reader) =>
        reader.PeekTag().HasSameClassAndValue(Asn1Tag.UtcTime) ? reader.ReadUtcTime() : reader.ReadGeneralizedTime();
}
