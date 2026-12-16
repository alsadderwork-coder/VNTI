using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Microsoft.IdentityModel.Tokens;
using Vnti.Contracts.Credentials;

namespace Vnti.UnitTests.Wallet;

/// <summary>ADR-027: x5c key resolution against pinned anchors (HAIP 1.0 sections 4.5.1 and 6.1.1).</summary>
public sealed class X509TrustTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    private static (System.Security.Cryptography.X509Certificates.X509Certificate2 Root, ECDsa RootKey) Ca(string name = "Test CA")
    {
        var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        return (CertificateFactory.CreateRoot(key, name, Now.AddDays(-1), Now.AddYears(1)), key);
    }

    private static string SignWith(ECDsa key, IEnumerable<System.Security.Cryptography.X509Certificates.X509Certificate2> chain) =>
        SdJwt.Issue(new JsonObject { ["iss"] = "https://node-tt.example", ["exp"] = Now.AddHours(1).ToUnixTimeSeconds(), ["vct"] = "t" }, new Dictionary<string, JsonNode?>(), new SigningCredentials(new ECDsaSecurityKey(key), SecurityAlgorithms.EcdsaSha256), CredentialProtocol.SdJwtVcType, new Dictionary<string, object> { ["x5c"] = X509Trust.HeaderValue(chain) }).TrimEnd('~');

    [Fact]
    public void A_leaf_under_a_pinned_root_resolves_to_its_key_and_names_its_issuer()
    {
        var (root, rootKey) = Ca();
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var leaf = CertificateFactory.CreateLeaf(root, rootKey, key, "Issuer", "https://node-tt.example", Now.AddDays(-1), Now.AddDays(30));
        var jws = SignWith(key, [leaf]);

        var resolved = X509Trust.KeyFor(jws, [root], Now, "https://node-tt.example");
        Assert.Equal(key.ExportSubjectPublicKeyInfo(), resolved.ECDsa.ExportSubjectPublicKeyInfo());
        Assert.Equal(["https://node-tt.example"], X509Trust.SubjectUris(leaf));
    }

    [Fact]
    public void Another_root_another_issuer_name_or_an_expired_leaf_is_refused()
    {
        var (root, rootKey) = Ca();
        var (other, _) = Ca("Other CA");
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var leaf = CertificateFactory.CreateLeaf(root, rootKey, key, "Issuer", "https://node-tt.example", Now.AddDays(-1), Now.AddDays(30));
        var jws = SignWith(key, [leaf]);

        Assert.Throws<CredentialException>(() => X509Trust.KeyFor(jws, [other], Now));
        Assert.Throws<CredentialException>(() => X509Trust.KeyFor(jws, [root], Now, "https://node-jm.example"));
        Assert.Throws<CredentialException>(() => X509Trust.KeyFor(jws, [root], Now.AddDays(60)));
    }

    [Fact]
    public void A_self_signed_signer_or_a_ca_certificate_is_refused()
    {
        var (root, rootKey) = Ca();
        Assert.Throws<CredentialException>(() => X509Trust.KeyFor(SignWith(rootKey, [root]), [root], Now));
    }

    [Fact]
    public void Issuer_trust_takes_x5c_only_through_anchors_and_plain_jws_only_through_keys()
    {
        var (root, rootKey) = Ca();
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var leaf = CertificateFactory.CreateLeaf(root, rootKey, key, "Issuer", "https://node-tt.example", Now.AddDays(-1), Now.AddDays(30));
        var withChain = SignWith(key, [leaf]);

        Assert.Throws<CredentialException>(() => IssuerTrust.FromKeys([new ECDsaSecurityKey(key)]).KeysFor(withChain, Now, null, "invalid_credential"));
        Assert.Single(IssuerTrust.FromRoots([root]).KeysFor(withChain, Now, "https://node-tt.example", "invalid_credential"));
    }
}
