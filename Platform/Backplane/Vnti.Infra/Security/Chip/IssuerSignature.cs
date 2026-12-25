using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Vnti.Infra.Security.Chip;

/// <summary>
/// The signature a CSCA put on a certificate or a CRL (both are SEQUENCE { toBeSigned, algorithm, BIT STRING }, RFC 5280).
/// RSA PKCS#1 v1.5 and ECDSA with SHA-256/384/512; any other algorithm is refused, not ignored.
/// </summary>
internal static class IssuerSignature
{
    private const string EcPublicKeyOid = "1.2.840.10045.2.1";

    private static readonly Dictionary<string, (HashAlgorithmName Hash, bool Ecdsa)> Algorithms = new(StringComparer.Ordinal)
    {
        ["1.2.840.113549.1.1.11"] = (HashAlgorithmName.SHA256, false),
        ["1.2.840.113549.1.1.12"] = (HashAlgorithmName.SHA384, false),
        ["1.2.840.113549.1.1.13"] = (HashAlgorithmName.SHA512, false),
        ["1.2.840.10045.4.3.2"] = (HashAlgorithmName.SHA256, true),
        ["1.2.840.10045.4.3.3"] = (HashAlgorithmName.SHA384, true),
        ["1.2.840.10045.4.3.4"] = (HashAlgorithmName.SHA512, true),
    };

    /// <summary>Whether the key of <paramref name="issuer"/> signed the object; gives the encoded part that was signed.</summary>
    /// <exception cref="NotSupportedException">The signature algorithm is not supported.</exception>
    /// <exception cref="AsnContentException">The object is not valid DER.</exception>
    public static bool Verify(ReadOnlyMemory<byte> der, X509Certificate2 issuer, out ReadOnlyMemory<byte> toBeSigned)
    {
        var outer = new AsnReader(der, AsnEncodingRules.DER).ReadSequence();
        toBeSigned = outer.ReadEncodedValue();
        var oid = outer.ReadSequence().ReadObjectIdentifier();
        var signature = outer.ReadBitString(out _);
        if (!Algorithms.TryGetValue(oid, out var algorithm))
        {
            throw new NotSupportedException($"signature algorithm {oid} is not supported");
        }

        if (algorithm.Ecdsa)
        {
            using var ec = issuer.GetECDsaPublicKey();
            return ec?.VerifyData(toBeSigned.Span, signature, algorithm.Hash, DSASignatureFormat.Rfc3279DerSequence) ?? false;
        }

        using var rsa = issuer.GetRSAPublicKey();
        return rsa?.VerifyData(toBeSigned.Span, signature, algorithm.Hash, RSASignaturePadding.Pkcs1) ?? false;
    }

    /// <summary>
    /// Whether the certificate writes the parameters of its elliptic curve out instead of naming the curve. Passport
    /// issuers do so, and OpenSSL refuses to build a chain with such a key (X509_V_ERR_EC_KEY_EXPLICIT_PARAMS).
    /// </summary>
    public static bool WritesOutCurve(X509Certificate2 certificate) =>
        certificate.PublicKey.Oid?.Value == EcPublicKeyOid
        && certificate.PublicKey.EncodedParameters?.RawData is [0x30, ..];
}
