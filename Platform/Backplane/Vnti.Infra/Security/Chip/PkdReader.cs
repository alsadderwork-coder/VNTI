using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Vnti.Core.Domain.Constants;

namespace Vnti.Infra.Security.Chip;

/// <summary>A certificate found in PKD material, with the issuing state its subject names (null when it names none VNTI knows).</summary>
public sealed record PkdCertificate(X509Certificate2 Certificate, string? IssuingCountry, bool IsCa, string Origin);

/// <summary>
/// A CSCA Master List in the file: who signed it and whether the signature verified. A list whose CMS signature does not
/// verify is refused whole. <paramref name="ChainedTo"/> names the CSCA that issued the signer, when one was found.
/// </summary>
public sealed record MasterListSignature(string Signer, bool SignatureValid, string? ChainedTo, int Certificates);

public sealed record PkdFile(IReadOnlyList<PkdCertificate> Certificates, IReadOnlyList<byte[]> Crls, IReadOnlyList<MasterListSignature> MasterLists, IReadOnlyList<string> Problems);

/// <summary>
/// Reads the material a government or the ICAO PKD publishes (ADR-057): CSCA certificates and CRLs in PEM or DER, CSCA
/// Master Lists (CMS SignedData, content type 2.23.136.1.1.2, Doc 9303 Part 12) and LDIF downloads (binary attributes
/// userCertificate, cACertificate, certificateRevocationList and pkdMasterListContent, RFC 2849 line folding). A master
/// list's CMS signature is checked; its signer is then looked for among the CSCAs already trusted and those in the file.
/// Nothing here trusts a certificate: the trust store stages each one for a second administrator.
/// </summary>
public static class PkdReader
{
    private const string MasterListContentType = "2.23.136.1.1.2";
    private static readonly string[] LdifAttributes = ["usercertificate;binary", "cacertificate;binary", "certificaterevocationlist;binary", "pkdmasterlistcontent", "pkdmasterlistcontent;binary"];

    /// <param name="trusted">CSCAs already active in the trust store, to chain a master list signer to.</param>
    /// <exception cref="InvalidDataException">The file holds nothing that could be read.</exception>
    public static PkdFile Read(byte[] file, IReadOnlyCollection<X509Certificate2> trusted)
    {
        var certificates = new List<PkdCertificate>();
        var crls = new List<byte[]>();
        var lists = new List<(SignedCms Cms, List<X509Certificate2> Members)>();
        var problems = new List<string>();
        var objects = 0;
        foreach (var der in Objects(file))
        {
            objects++;
            if (!Classify(der, certificates, crls, lists))
            {
                problems.Add($"object {objects}: not a certificate, CRL or CSCA master list");
            }
        }

        if (certificates.Count == 0 && crls.Count == 0 && lists.Count == 0)
        {
            throw new InvalidDataException("the file holds no certificate, CRL or CSCA master list that could be read");
        }

        var signatures = new List<MasterListSignature>();
        var pool = trusted.Concat(certificates.Select(c => c.Certificate)).Concat(lists.SelectMany(l => l.Members)).ToList();
        foreach (var (cms, members) in lists)
        {
            var signer = cms.SignerInfos.Count > 0 ? cms.SignerInfos[0].Certificate : null;
            try
            {
                cms.CheckSignature(verifySignatureOnly: true);
            }
            catch (CryptographicException e)
            {
                signatures.Add(new MasterListSignature(signer?.Subject ?? "unknown signer", false, null, members.Count));
                problems.Add($"a master list was refused: its signature does not verify ({e.Message})");
                continue;
            }

            var chainedTo = signer is null ? null : IssuerOf(signer, pool, trusted);
            signatures.Add(new MasterListSignature(signer?.Subject ?? "unknown signer", true, chainedTo, members.Count));
            certificates.AddRange(members.Select(m => Describe(m, $"master list signed by {signer?.Subject ?? "an unknown signer"}")));
        }

        var unique = certificates.DistinctBy(c => Thumbprint(c.Certificate)).ToList();
        return new PkdFile(unique, crls, signatures, problems);
    }

    public static string Thumbprint(X509Certificate2 certificate) => PassiveAuthenticator.Thumbprint(certificate);

    /// <summary>The issuer of a CRL (TBSCertList, RFC 5280 section 5.1), to find the CSCA that should have signed it.</summary>
    public static X500DistinguishedName CrlIssuer(byte[] der)
    {
        var tbs = new AsnReader(der, AsnEncodingRules.DER).ReadSequence().ReadSequence();
        if (tbs.PeekTag().HasSameClassAndValue(Asn1Tag.Integer))
        {
            tbs.ReadInteger();
        }

        tbs.ReadSequence();
        return new X500DistinguishedName(tbs.ReadEncodedValue().Span);
    }

    private static PkdCertificate Describe(X509Certificate2 certificate, string origin) => new(
        certificate,
        IsoCountries.IssuingStateOf(CountryOf(certificate.SubjectName)),
        certificate.Extensions.OfType<X509BasicConstraintsExtension>().FirstOrDefault() is { CertificateAuthority: true },
        origin);

    /// <summary>The CSCA (from <paramref name="pool"/>) whose key signed <paramref name="signer"/>, marked when it is already trusted.</summary>
    private static string? IssuerOf(X509Certificate2 signer, List<X509Certificate2> pool, IReadOnlyCollection<X509Certificate2> trusted)
    {
        foreach (var candidate in pool.Where(c => c.SubjectName.RawData.AsSpan().SequenceEqual(signer.IssuerName.RawData)))
        {
            using var chain = new X509Chain();
            chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
            chain.ChainPolicy.CustomTrustStore.Add(candidate);
            chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
            // A list stays readable after its signer expires; the trust store judges each CSCA's own dates.
            chain.ChainPolicy.VerificationFlags = X509VerificationFlags.IgnoreNotTimeValid | X509VerificationFlags.IgnoreWrongUsage;
            if (chain.Build(signer))
            {
                return candidate.Subject + (trusted.Any(t => t.RawData.AsSpan().SequenceEqual(candidate.RawData)) ? " (already trusted)" : " (in this file, not yet trusted)");
            }
        }

        return null;
    }

    private static string? CountryOf(X500DistinguishedName name)
    {
        foreach (var rdn in name.EnumerateRelativeDistinguishedNames())
        {
            if (rdn.GetSingleElementType().Value == "2.5.4.6")
            {
                return rdn.GetSingleElementValue();
            }
        }

        return null;
    }

    private static bool Classify(byte[] der, List<PkdCertificate> certificates, List<byte[]> crls, List<(SignedCms, List<X509Certificate2>)> lists)
    {
        try
        {
            certificates.Add(Describe(X509CertificateLoader.LoadCertificate(der), "certificate"));
            return true;
        }
        catch (CryptographicException)
        {
        }

        try
        {
            var signed = new SignedCms();
            signed.Decode(der);
            if (signed.ContentInfo.ContentType.Value != MasterListContentType)
            {
                return false;
            }

            // CscaMasterList ::= SEQUENCE { version INTEGER, certList SET OF Certificate } (Doc 9303 Part 12).
            var members = new List<X509Certificate2>();
            var list = new AsnReader(signed.ContentInfo.Content, AsnEncodingRules.BER).ReadSequence();
            list.ReadInteger();
            var set = list.ReadSetOf(skipSortOrderValidation: true);
            while (set.HasData)
            {
                members.Add(X509CertificateLoader.LoadCertificate(set.ReadEncodedValue().Span));
            }

            lists.Add((signed, members));
            return true;
        }
        catch (Exception e) when (e is CryptographicException or AsnContentException)
        {
        }

        try
        {
            CrlIssuer(der);
            crls.Add(der);
            return true;
        }
        catch (Exception e) when (e is CryptographicException or AsnContentException)
        {
            return false;
        }
    }

    /// <summary>The DER objects in a file: PEM blocks, LDIF binary attributes, or the whole file as DER.</summary>
    private static IEnumerable<byte[]> Objects(byte[] file)
    {
        var text = LooksLikeText(file) ? Encoding.ASCII.GetString(file) : null;
        if (text is not null && text.Contains("-----BEGIN ", StringComparison.Ordinal))
        {
            foreach (var label in new[] { "CERTIFICATE", "X509 CRL", "CMS", "PKCS7" })
            {
                var marker = $"-----BEGIN {label}-----";
                var at = 0;
                while ((at = text.IndexOf(marker, at, StringComparison.Ordinal)) >= 0)
                {
                    var end = text.IndexOf($"-----END {label}-----", at, StringComparison.Ordinal);
                    if (end < 0)
                    {
                        break;
                    }

                    yield return Convert.FromBase64String(string.Concat(text[(at + marker.Length)..end].Where(c => !char.IsWhiteSpace(c))));
                    at = end;
                }
            }

            yield break;
        }

        if (text is not null && text.Contains("::", StringComparison.Ordinal))
        {
            foreach (var value in LdifBinaryValues(text))
            {
                yield return value;
            }

            yield break;
        }

        yield return file;
    }

    private static IEnumerable<byte[]> LdifBinaryValues(string text)
    {
        // LDIF folds long lines: a line starting with one space continues the previous one (RFC 2849).
        var lines = new List<StringBuilder>();
        foreach (var raw in text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            if (raw.StartsWith(' ') && lines.Count > 0)
            {
                lines[^1].Append(raw, 1, raw.Length - 1);
            }
            else
            {
                lines.Add(new StringBuilder(raw));
            }
        }

        foreach (var builder in lines)
        {
            var line = builder.ToString();
            var separator = line.IndexOf("::", StringComparison.Ordinal);
            if (separator > 0 && LdifAttributes.Contains(line[..separator].Trim().ToLowerInvariant()))
            {
                yield return Convert.FromBase64String(line[(separator + 2)..].Trim());
            }
        }
    }

    private static bool LooksLikeText(byte[] file) => file.Length > 0 && file.Take(512).All(b => b is 9 or 10 or 13 or (>= 32 and < 127));
}
