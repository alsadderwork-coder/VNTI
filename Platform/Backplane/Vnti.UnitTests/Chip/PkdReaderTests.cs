using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Vnti.Infra.Security.Chip;

namespace Vnti.UnitTests.Chip;

public sealed class PkdReaderTests
{
    [Fact]
    public void Reads_a_folded_ldif_and_maps_the_subject_country()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var csca = Ca("CN=Test CSCA, C=JO", key);
        var b64 = Convert.ToBase64String(csca.RawData);
        var folded = new StringBuilder("cACertificate;binary:: ");
        for (var i = 0; i < b64.Length; i += 60)
        {
            folded.Append(i == 0 ? b64[..Math.Min(60, b64.Length)] : "\n " + b64[i..Math.Min(i + 60, b64.Length)]);
        }

        var ldif = $"version: 1\n\ndn: cn=x,c=JO,dc=data\nobjectClass: top\n{folded}\n\n";
        var file = PkdReader.Read(Encoding.ASCII.GetBytes(ldif), []);

        var found = Assert.Single(file.Certificates);
        Assert.Equal("JOR", found.IssuingCountry);
        Assert.True(found.IsCa);
    }

    [Fact]
    public void Master_list_signature_is_checked_and_its_signer_chained()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var csca = Ca("CN=Test CSCA, C=JM", key);
        using var signerKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=Test Master List Signer, C=JM", signerKey, HashAlgorithmName.SHA256);
        using var issued = request.Create(csca, DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1), [1, 2, 3]);
        using var signer = issued.CopyWithPrivateKey(signerKey);
        var list = MasterList(csca, signer);

        var trusted = PkdReader.Read(list, [csca]);
        var signature = Assert.Single(trusted.MasterLists);
        Assert.True(signature.SignatureValid);
        Assert.Contains("already trusted", signature.ChainedTo, StringComparison.Ordinal);
        Assert.Equal("JAM", Assert.Single(trusted.Certificates).IssuingCountry);

        // One flipped byte near the end (inside the signature) refuses the list and its certificates.
        list[^5] ^= 0x01;
        var tampered = PkdReader.Read(list, [csca]);
        Assert.False(Assert.Single(tampered.MasterLists).SignatureValid);
        Assert.Empty(tampered.Certificates);
    }

    [Fact]
    public void A_file_with_nothing_readable_is_refused() =>
        Assert.Throws<InvalidDataException>(() => PkdReader.Read(Encoding.ASCII.GetBytes("hello"), []));

    private static byte[] MasterList(X509Certificate2 member, X509Certificate2 signer)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            writer.WriteInteger(0);
            using (writer.PushSetOf())
            {
                writer.WriteEncodedValue(member.RawData);
            }
        }

        var cms = new SignedCms(new ContentInfo(new Oid("2.23.136.1.1.2"), writer.Encode()));
        cms.ComputeSignature(new CmsSigner(SubjectIdentifierType.IssuerAndSerialNumber, signer) { IncludeOption = X509IncludeOption.EndCertOnly });
        return cms.Encode();
    }

    private static X509Certificate2 Ca(string subject, ECDsa key)
    {
        var request = new CertificateRequest(subject, key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, true, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
        return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(10));
    }
}
