using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Vnti.Api.Common.Federation;

namespace Vnti.IntegrationTests.Transport;

/// <summary>Federation mTLS check (synthetic CA, no network): chain to the federation CA and CN = sender.</summary>
public sealed class FederationMtlsTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("vnti-mtls-").FullName;
    private readonly X509Certificate2 _ca;

    public FederationMtlsTests()
    {
        using var caKey = RSA.Create(3072);
        var request = new CertificateRequest("CN=Synthetic federation CA", caKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign, true));
        _ca = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1));
        File.WriteAllText(Path.Combine(_directory, "ca.pem"), _ca.ExportCertificatePem());
    }

    private static X509Certificate2 Issue(X509Certificate2 issuer, string commonName)
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest($"CN={commonName}", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.2")], false));
        return request.Create(issuer, DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30), RandomNumberGenerator.GetBytes(8));
    }

    [Fact]
    public void A_certificate_from_the_federation_ca_for_the_sender_is_accepted_and_anything_else_is_refused()
    {
        var mtls = new FederationMtls(new FederationMtlsOptions { Required = true, CaBundlePath = Path.Combine(_directory, "ca.pem") }, TimeProvider.System);
        Assert.Null(mtls.Check(Issue(_ca, "node:JM"), "node:JM"));
        Assert.Contains("node:TT", mtls.Check(Issue(_ca, "node:JM"), "node:TT"), StringComparison.Ordinal);
        Assert.Equal("no client certificate", mtls.Check(null, "node:JM"));

        using var otherKey = RSA.Create(3072);
        var otherRequest = new CertificateRequest("CN=Other CA", otherKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        otherRequest.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        using var otherCa = otherRequest.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1));
        Assert.Contains("chain", mtls.Check(Issue(otherCa, "node:JM"), "node:JM"), StringComparison.Ordinal);
    }

    [Fact]
    public void When_not_required_nothing_is_checked_and_a_required_option_needs_a_ca_bundle()
    {
        Assert.Null(new FederationMtls(new FederationMtlsOptions(), TimeProvider.System).Check(null, "home"));
        Assert.Throws<InvalidOperationException>(() => new FederationMtls(new FederationMtlsOptions { Required = true }, TimeProvider.System));
    }

    public void Dispose()
    {
        _ca.Dispose();
        Directory.Delete(_directory, recursive: true);
    }
}
