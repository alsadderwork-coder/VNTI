using System.Collections.Concurrent;
using System.Formats.Asn1;
using System.Numerics;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace Vnti.Simulation.Api;

/// <param name="Crl">The CSCA's CRL; null for an uploaded CSCA whose CRL was not supplied (Passive Authentication is then inconclusive).</param>
public sealed record SyntheticTrustMaterial(string IssuingCountry, string Certificate, string? Crl);

public sealed record SyntheticChip(string Sod, IReadOnlyDictionary<int, string> DataGroups);

/// <summary>
/// Synthetic ePassport PKI for the pilot (no real CSCA, no real chip). Per issuing state: a CSCA, a
/// valid Document Signer and a revoked Document Signer listed on the CSCA's CRL. Chips are produced
/// as an EF.SOD (tag 0x77 around CMS SignedData over an LDS Security Object with SHA-256 data group hashes),
/// DG1 (TD3 MRZ) and DG2 (synthetic bytes, no face image). Keys live in memory only.
/// Document number prefixes: NOCHIP (no chip), BADCHIP (DG2 altered after signing), REVOKED (signed
/// by the revoked Document Signer), FOREIGN (signed under a CSCA no trust store holds).
/// </summary>
public sealed class SyntheticChipIssuer
{
    private const string LdsSecurityObjectOid = "2.23.136.1.1.1";
    private const string Sha256Oid = "2.16.840.1.101.3.4.2.1";

    /// <summary>Issuing states whose CSCA exists from start-up, so the home service can import them.</summary>
    public static readonly string[] PilotIssuers = ["JOR", "JAM", "TTO", "GBR", "IND", "EGY", "PAK", "PHL", "FRA", "USA"];

    private readonly ConcurrentDictionary<string, CountryPki> _pki = new(StringComparer.Ordinal);

    public SyntheticChipIssuer()
    {
        foreach (var country in PilotIssuers)
        {
            Pki(country);
        }
    }

    public IReadOnlyList<SyntheticTrustMaterial> TrustMaterial() =>
        PilotIssuers.Select(c => Pki(c)).Select(p => new SyntheticTrustMaterial(p.Country, Convert.ToBase64String(p.Csca.RawData), Convert.ToBase64String(p.Crl))).ToList();

    /// <summary>The CSCA and CRL for one issuing state, created on first use (also outside the pilot set).</summary>
    public SyntheticTrustMaterial TrustMaterialFor(string issuingCountry)
    {
        var pki = Pki(issuingCountry.ToUpperInvariant());
        return new SyntheticTrustMaterial(pki.Country, Convert.ToBase64String(pki.Csca.RawData), Convert.ToBase64String(pki.Crl));
    }

    /// <param name="extraGroups">ADR-063: further data groups (DG14, DG15 with a simulated chip's public keys) to sign into the SOD.</param>
    /// <param name="expires">ADR-083: the date of expiry in DG1; left as filler when the caller does not know it.</param>
    public SyntheticChip Issue(string issuingCountry, string documentNumber, string surname, string givenNames, DateOnly dateOfBirth, string faceToken, IReadOnlyDictionary<int, byte[]>? extraGroups = null, DateOnly? expires = null)
    {
        var number = documentNumber.ToUpperInvariant();
        var foreign = number.StartsWith("FOREIGN", StringComparison.Ordinal);
        var pki = foreign ? Pki("ZZZ-" + issuingCountry) : Pki(issuingCountry.ToUpperInvariant());
        var signer = number.StartsWith("REVOKED", StringComparison.Ordinal) ? pki.RevokedSigner : pki.Signer;

        // ADR-063 (walkthrough item 6): a number starting MISMATCH carries another date of birth in DG1, to test the comparison.
        var printedBirth = number.StartsWith("MISMATCH", StringComparison.Ordinal) ? dateOfBirth.AddDays(1) : dateOfBirth;
        var dg1 = Dg1(Td3(issuingCountry.ToUpperInvariant(), number, surname, givenNames, printedBirth, expires));
        var dg2 = Encoding.UTF8.GetBytes($"synthetic-dg2:{faceToken}");
        var hashes = new Dictionary<int, byte[]> { [1] = SHA256.HashData(dg1), [2] = SHA256.HashData(dg2) };
        foreach (var (group, content) in extraGroups ?? new Dictionary<int, byte[]>())
        {
            hashes[group] = SHA256.HashData(content);
        }

        var lds = LdsSecurityObject(hashes);

        var cms = new SignedCms(new ContentInfo(new Oid(LdsSecurityObjectOid), lds), detached: false);
        var cmsSigner = new CmsSigner(SubjectIdentifierType.IssuerAndSerialNumber, signer)
        {
            DigestAlgorithm = new Oid(Sha256Oid),
            IncludeOption = X509IncludeOption.EndCertOnly,
        };
        cms.ComputeSignature(cmsSigner);

        if (number.StartsWith("BADCHIP", StringComparison.Ordinal))
        {
            dg2 = Encoding.UTF8.GetBytes($"substituted-dg2:{faceToken}");
        }

        var groups = new Dictionary<int, string> { [1] = Convert.ToBase64String(dg1), [2] = Convert.ToBase64String(dg2) };
        foreach (var (group, content) in extraGroups ?? new Dictionary<int, byte[]>())
        {
            groups[group] = Convert.ToBase64String(content);
        }

        return new SyntheticChip(Convert.ToBase64String(EfSod(cms.Encode())), groups);
    }

    private CountryPki Pki(string country) => _pki.GetOrAdd(country, static c => CountryPki.Create(c));

    private static byte[] LdsSecurityObject(Dictionary<int, byte[]> hashes)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            writer.WriteInteger(BigInteger.Zero);
            using (writer.PushSequence())
            {
                writer.WriteObjectIdentifier(Sha256Oid);
            }

            using (writer.PushSequence())
            {
                foreach (var (number, hash) in hashes.OrderBy(h => h.Key))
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

    /// <summary>EF.SOD as a real chip holds it: the CMS SignedData inside tag 0x77 (Doc 9303 Part 10).</summary>
    private static byte[] EfSod(byte[] signedData)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence(new Asn1Tag(TagClass.Application, 0x17)))
        {
            writer.WriteEncodedValue(signedData);
        }

        return writer.Encode();
    }

    private static byte[] Dg1(string mrz)
    {
        var value = Encoding.ASCII.GetBytes(mrz);
        byte[] inner = [0x5F, 0x1F, (byte)value.Length, .. value];
        return [0x61, (byte)inner.Length, .. inner];
    }

    /// <summary>TD3 MRZ (2 x 44) per Doc 9303 Part 4, with check digits. Without an expiry date the field is left as filler.</summary>
    private static string Td3(string issuer, string number, string surname, string givenNames, DateOnly dateOfBirth, DateOnly? expires)
    {
        static string Clean(string value) => new(value.ToUpperInvariant().Select(ch => char.IsAsciiLetterOrDigit(ch) ? ch : '<').ToArray());

        var line1 = $"P<{issuer}{Clean(surname)}<<{Clean(givenNames)}".PadRight(44, '<')[..44];
        string field, check, optional;
        if (number.Length <= 9)
        {
            field = number.PadRight(9, '<');
            check = CheckDigit(field).ToString(System.Globalization.CultureInfo.InvariantCulture);
            optional = new string('<', 14);
        }
        else
        {
            field = number[..9];
            check = "<";
            var rest = number[9..];
            optional = (rest + CheckDigit(number).ToString(System.Globalization.CultureInfo.InvariantCulture)).PadRight(14, '<')[..14];
        }

        var dob = dateOfBirth.ToString("yyMMdd", System.Globalization.CultureInfo.InvariantCulture);
        var expiry = expires?.ToString("yyMMdd", System.Globalization.CultureInfo.InvariantCulture);
        var line2 = $"{field}{check}{issuer}{dob}{CheckDigit(dob)}<{(expiry is null ? "<<<<<<<" : $"{expiry}{CheckDigit(expiry)}")}{optional}{CheckDigit(optional)}";
        line2 += CheckDigit(line2[..10] + line2[13..20] + line2[21..43]);
        return line1 + line2;
    }

    private static int CheckDigit(string value)
    {
        int[] weights = [7, 3, 1];
        var sum = 0;
        for (var i = 0; i < value.Length; i++)
        {
            var ch = value[i];
            var v = ch switch
            {
                >= '0' and <= '9' => ch - '0',
                >= 'A' and <= 'Z' => ch - 'A' + 10,
                _ => 0,
            };
            sum += v * weights[i % 3];
        }

        return sum % 10;
    }

    /// <summary>
    /// A CSCA Master List (Doc 9303 Part 12: CMS SignedData, content type 2.23.136.1.1.2) holding every synthetic CSCA,
    /// signed by a synthetic master list signer that <paramref name="signedBy"/>'s CSCA issued (ADR-057 demo).
    /// </summary>
    public byte[] MasterList(string signedBy = "JOR")
    {
        var signer = Pki(signedBy).ListSigner;
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            writer.WriteInteger(0);
            using (writer.PushSetOf())
            {
                foreach (var country in PilotIssuers)
                {
                    writer.WriteEncodedValue(Pki(country).Csca.RawData);
                }
            }
        }

        var cms = new SignedCms(new ContentInfo(new Oid("2.23.136.1.1.2"), writer.Encode()));
        cms.ComputeSignature(new CmsSigner(SubjectIdentifierType.IssuerAndSerialNumber, signer) { IncludeOption = X509IncludeOption.EndCertOnly });
        return cms.Encode();
    }

    /// <summary>ISO 3166-1 alpha-2 of the simulator's issuing states, for the C attribute of their synthetic certificates.</summary>
    private static readonly Dictionary<string, string> Alpha2 = new(StringComparer.Ordinal)
    {
        ["JOR"] = "JO", ["JAM"] = "JM", ["TTO"] = "TT", ["GBR"] = "GB", ["IND"] = "IN", ["EGY"] = "EG", ["PAK"] = "PK", ["PHL"] = "PH", ["FRA"] = "FR", ["USA"] = "US",
        ["BRB"] = "BB", ["GUY"] = "GY", ["BHS"] = "BS", ["HTI"] = "HT", ["SUR"] = "SR", ["BLZ"] = "BZ", ["SYR"] = "SY", ["KEN"] = "KE", ["NGA"] = "NG", ["GHA"] = "GH",
        ["RWA"] = "RW", ["UGA"] = "UG", ["SEN"] = "SN", ["CIV"] = "CI", ["AGO"] = "AO", ["ZMB"] = "ZM", ["ZAF"] = "ZA",
    };

    private sealed record CountryPki(string Country, X509Certificate2 Csca, X509Certificate2 Signer, X509Certificate2 RevokedSigner, byte[] Crl, X509Certificate2 ListSigner)
    {
        public static CountryPki Create(string country)
        {
            var now = DateTimeOffset.UtcNow;
            using var cscaKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            // The subject names the issuing state (C) as a real CSCA does, so PKD imports can file it; CN and O mark it synthetic.
            var c = Alpha2.GetValueOrDefault(country, "ZZ");
            var cscaName = new X500DistinguishedName($"CN=Synthetic CSCA {country}, O=VNTI pilot simulator, C={c}");
            var cscaRequest = new CertificateRequest(cscaName, cscaKey, HashAlgorithmName.SHA256);
            cscaRequest.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, true, 0, true));
            cscaRequest.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
            cscaRequest.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(cscaRequest.PublicKey, false));
            var csca = cscaRequest.CreateSelfSigned(now.AddDays(-1), now.AddYears(15));

            var signer = IssueSigner(csca, country, "DS1", now);
            var revoked = IssueSigner(csca, country, "DS-REVOKED", now);
            var listSigner = IssueSigner(csca, country, "Master List Signer", now);
            var crlBuilder = new CertificateRevocationListBuilder();
            crlBuilder.AddEntry(revoked, now.AddMinutes(-5), X509RevocationReason.KeyCompromise);
            var crl = crlBuilder.Build(csca, BigInteger.One, now.AddDays(30), HashAlgorithmName.SHA256);
            return new CountryPki(country, X509CertificateLoader.LoadCertificate(csca.RawData), signer, revoked, crl, listSigner);
        }

        private static X509Certificate2 IssueSigner(X509Certificate2 csca, string country, string name, DateTimeOffset now)
        {
            // Not disposed: the returned certificate keeps using this key for the simulator's lifetime.
            var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            var request = new CertificateRequest(new X500DistinguishedName($"CN=Synthetic {name} {country}, O=VNTI pilot simulator, C={Alpha2.GetValueOrDefault(country, "ZZ")}"), key, HashAlgorithmName.SHA256);
            request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
            request.CertificateExtensions.Add(X509AuthorityKeyIdentifierExtension.CreateFromCertificate(csca, true, false));
            var serial = RandomNumberGenerator.GetBytes(8);
            serial[0] &= 0x7F;
            using var issued = request.Create(csca, now.AddDays(-1), now.AddYears(11), serial);
            return issued.CopyWithPrivateKey(key);
        }
    }
}
