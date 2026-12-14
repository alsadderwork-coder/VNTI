using System.Numerics;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using Vnti.Infra.Security.Chip;

namespace Vnti.UnitTests.Chip;

/// <summary>Passive Authentication (FR-ID-015, 016) against a synthetic CSCA, Document Signer and CRL.</summary>
public sealed class PassiveAuthenticatorTests : IDisposable
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    private readonly ECDsa _cscaKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly ECDsa _signerKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly X509Certificate2 _csca;
    private readonly X509Certificate2 _signer;

    public PassiveAuthenticatorTests()
    {
        _csca = Ca("CN=Test CSCA, C=ZZ", _cscaKey);
        _signer = Signer(_csca, _signerKey);
    }

    public void Dispose()
    {
        _csca.Dispose();
        _signer.Dispose();
        _cscaKey.Dispose();
        _signerKey.Dispose();
    }

    [Fact]
    public void Genuine_chip_passes_and_binds_to_the_declared_document()
    {
        var (sod, groups) = Chip("JOR1234567");
        var result = PassiveAuthenticator.Verify(sod, groups, [Material(Crl())], Now, "JOR1234567");
        Assert.Equal(PassiveAuthenticationOutcome.Passed, result.Outcome);
        Assert.Equal([1, 2], result.DataGroupsVerified);
        Assert.Equal(PassiveAuthenticator.Thumbprint(_csca), result.CscaThumbprint);
    }

    [Fact]
    public void Altered_data_group_fails()
    {
        var (sod, groups) = Chip("AB123456");
        groups[2] = [1, 2, 3];
        var result = PassiveAuthenticator.Verify(sod, groups, [Material(Crl())], Now);
        Assert.Equal(PassiveAuthenticationOutcome.Failed, result.Outcome);
        Assert.Contains("DG2", result.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Chip_of_another_document_fails()
    {
        var (sod, groups) = Chip("AB123456");
        Assert.Equal(PassiveAuthenticationOutcome.Failed, PassiveAuthenticator.Verify(sod, groups, [Material(Crl())], Now, "ZZ999999").Outcome);
    }

    [Fact]
    public void Revoked_document_signer_fails()
    {
        var (sod, groups) = Chip("AB123456");
        Assert.Equal(PassiveAuthenticationOutcome.Failed, PassiveAuthenticator.Verify(sod, groups, [Material(Crl(_signer))], Now).Outcome);
    }

    [Fact]
    public void Unknown_csca_or_missing_crl_is_inconclusive_not_failed()
    {
        var (sod, groups) = Chip("AB123456");
        using var otherKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var other = Ca("CN=Other CSCA, C=ZZ", otherKey);
        Assert.Equal(PassiveAuthenticationOutcome.Inconclusive, PassiveAuthenticator.Verify(sod, groups, [new CscaTrustMaterial(other, new HashSet<string>(), Now.AddDays(1))], Now).Outcome);
        Assert.Equal(PassiveAuthenticationOutcome.Inconclusive, PassiveAuthenticator.Verify(sod, groups, [new CscaTrustMaterial(_csca, new HashSet<string>(), null)], Now).Outcome);
    }

    [Fact]
    public void Crl_signed_by_another_ca_is_refused()
    {
        using var otherKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var other = Ca("CN=Test CSCA, C=ZZ", otherKey);
        var crl = new CertificateRevocationListBuilder().Build(other, BigInteger.One, Now.AddDays(30), HashAlgorithmName.SHA256);
        Assert.Throws<CryptographicException>(() => CrlReader.ReadAndVerify(crl, _csca));
    }

    [Fact]
    public void Long_document_numbers_use_the_optional_data_element()
    {
        Assert.Equal("JOR1234567", Dg1.DocumentNumber(Dg1.Encode(Mrz("JOR1234567"))));
        Assert.Equal("AB123456", Dg1.DocumentNumber(Dg1.Encode(Mrz("AB123456"))));
    }

    private CscaTrustMaterial Material(byte[] crl)
    {
        var content = CrlReader.ReadAndVerify(crl, _csca);
        return new CscaTrustMaterial(_csca, content.RevokedSerials.ToHashSet(StringComparer.Ordinal), content.NextUpdate);
    }

    private byte[] Crl(params X509Certificate2[] revoked)
    {
        var builder = new CertificateRevocationListBuilder();
        foreach (var certificate in revoked)
        {
            builder.AddEntry(certificate);
        }

        return builder.Build(_csca, BigInteger.One, Now.AddDays(30), HashAlgorithmName.SHA256);
    }

    private (byte[] Sod, Dictionary<int, byte[]> Groups) Chip(string number)
    {
        var groups = new Dictionary<int, byte[]> { [1] = Dg1.Encode(Mrz(number)), [2] = [9, 9, 9] };
        var lds = new LdsSecurityObject(LdsSecurityObject.Sha256Oid, groups.ToDictionary(g => g.Key, g => SHA256.HashData(g.Value))).Encode();
        var cms = new SignedCms(new ContentInfo(new Oid(LdsSecurityObject.ContentTypeOid), lds));
        cms.ComputeSignature(new CmsSigner(SubjectIdentifierType.IssuerAndSerialNumber, _signer) { DigestAlgorithm = new Oid(LdsSecurityObject.Sha256Oid), IncludeOption = X509IncludeOption.EndCertOnly });
        return (cms.Encode(), groups);
    }

    /// <summary>TD3 MRZ with filler check digits; only the document number layout matters here.</summary>
    private static string Mrz(string number)
    {
        var line1 = "P<JORTEST<<TRAVELLER".PadRight(44, '<');
        var line2 = number.Length <= 9
            ? number.PadRight(9, '<') + "0JOR9001010<<<<<<<<" + new string('<', 14) + "00"
            : number[..9] + "<JOR9001010<<<<<<<<" + (number[9..] + "0").PadRight(14, '<') + "00";
        return line1 + line2;
    }

    private static X509Certificate2 Ca(string name, ECDsa key)
    {
        var request = new CertificateRequest(name, key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, true, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
        request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, false));
        return request.CreateSelfSigned(Now.AddDays(-1), Now.AddYears(10));
    }

    private static X509Certificate2 Signer(X509Certificate2 csca, ECDsa key)
    {
        var request = new CertificateRequest("CN=Test DS, C=ZZ", key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
        request.CertificateExtensions.Add(X509AuthorityKeyIdentifierExtension.CreateFromCertificate(csca, true, false));
        using var issued = request.Create(csca, Now.AddDays(-1), Now.AddYears(5), [0x01, 0x23, 0x45, 0x67]);
        return issued.CopyWithPrivateKey(key);
    }
}
