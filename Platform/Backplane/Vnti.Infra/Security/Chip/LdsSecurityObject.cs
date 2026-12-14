using System.Formats.Asn1;
using System.Numerics;
using System.Security.Cryptography;

namespace Vnti.Infra.Security.Chip;

/// <summary>
/// The LDS Security Object carried in the Document Security Object (SOD) of an eMRTD (ICAO Doc 9303
/// Part 10): the hash algorithm and one hash per data group. Only the fields Passive Authentication
/// needs are read; ldsVersionInfo is ignored.
/// <code>
/// LDSSecurityObject ::= SEQUENCE {
///   version LDSSecurityObjectVersion,
///   hashAlgorithm DigestAlgorithmIdentifier,
///   dataGroupHashValues SEQUENCE SIZE (2..ub-DataGroups) OF DataGroupHash,
///   ldsVersionInfo LDSVersionInfo OPTIONAL }
/// DataGroupHash ::= SEQUENCE { dataGroupNumber DataGroupNumber, dataGroupHashValue OCTET STRING }
/// </code>
/// </summary>
public sealed record LdsSecurityObject(string HashAlgorithmOid, IReadOnlyDictionary<int, byte[]> DataGroupHashes)
{
    /// <summary>id-icao-mrtd-security-ldsSecurityObject, the eContentType of the SOD.</summary>
    public const string ContentTypeOid = "2.23.136.1.1.1";

    public const string Sha256Oid = "2.16.840.1.101.3.4.2.1";
    public const string Sha384Oid = "2.16.840.1.101.3.4.2.2";
    public const string Sha512Oid = "2.16.840.1.101.3.4.2.3";

    public static LdsSecurityObject Decode(ReadOnlyMemory<byte> encoded)
    {
        var reader = new AsnReader(encoded, AsnEncodingRules.DER);
        var sequence = reader.ReadSequence();
        _ = sequence.ReadInteger();
        var algorithm = sequence.ReadSequence();
        var oid = algorithm.ReadObjectIdentifier();
        var hashes = new Dictionary<int, byte[]>();
        var groups = sequence.ReadSequence();
        while (groups.HasData)
        {
            var group = groups.ReadSequence();
            var number = (int)group.ReadInteger();
            hashes[number] = group.ReadOctetString();
        }

        return new LdsSecurityObject(oid, hashes);
    }

    public byte[] Encode()
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            writer.WriteInteger(BigInteger.Zero);
            using (writer.PushSequence())
            {
                writer.WriteObjectIdentifier(HashAlgorithmOid);
            }

            using (writer.PushSequence())
            {
                foreach (var (number, hash) in DataGroupHashes.OrderBy(h => h.Key))
                {
                    using (writer.PushSequence())
                    {
                        writer.WriteInteger(number);
                        writer.WriteOctetString(hash);
                    }
                }
            }
        }

        return writer.Encode();
    }

    /// <summary>Hashes data with the algorithm named by the SOD; null when VNTI does not support it.</summary>
    public static byte[]? Hash(string oid, ReadOnlySpan<byte> data) => oid switch
    {
        Sha256Oid => SHA256.HashData(data),
        Sha384Oid => SHA384.HashData(data),
        Sha512Oid => SHA512.HashData(data),
        _ => null,
    };
}
