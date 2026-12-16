using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Microsoft.IdentityModel.Tokens;
using Vnti.Contracts.Credentials;

namespace Vnti.UnitTests.Wallet;

/// <summary>ADR-027 building blocks: DPoP proofs, client and key attestations, Android key attestation.</summary>
public sealed class HaipTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    [Fact]
    public async Task A_dpop_proof_binds_method_uri_token_and_key()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var proof = Dpop.CreateProof(key, "POST", "https://node.example/oid4vci/credential?x=1", Now, "token-1", "n-1");
        var verified = await Dpop.VerifyAsync(proof, "POST", "https://node.example/oid4vci/credential", Now.AddSeconds(30), "token-1");
        Assert.Equal(EcJwk.Thumbprint(EcJwk.PublicJwk(key)), verified.Thumbprint);
        Assert.Equal("n-1", verified.Nonce);

        Assert.Equal(Dpop.InvalidProofError, (await Assert.ThrowsAsync<CredentialException>(() => Dpop.VerifyAsync(proof, "GET", "https://node.example/oid4vci/credential", Now, "token-1"))).Code);
        Assert.Equal(Dpop.InvalidProofError, (await Assert.ThrowsAsync<CredentialException>(() => Dpop.VerifyAsync(proof, "POST", "https://node.example/oid4vci/token", Now, "token-1"))).Code);
        Assert.Equal(Dpop.InvalidProofError, (await Assert.ThrowsAsync<CredentialException>(() => Dpop.VerifyAsync(proof, "POST", "https://node.example/oid4vci/credential", Now, "token-2"))).Code);
        Assert.Equal(Dpop.InvalidProofError, (await Assert.ThrowsAsync<CredentialException>(() => Dpop.VerifyAsync(proof, "POST", "https://node.example/oid4vci/credential", Now.AddMinutes(10), "token-1"))).Code);
        Assert.Equal("invalid_token", (await Assert.ThrowsAsync<CredentialException>(() => Dpop.VerifyAsync(proof, "POST", "https://node.example/oid4vci/credential", Now, "token-1", "another-thumbprint"))).Code);
        Assert.Equal(Dpop.InvalidProofError, (await Assert.ThrowsAsync<CredentialException>(() => Dpop.VerifyAsync(proof + "," + proof, "POST", "https://node.example/oid4vci/credential", Now, "token-1"))).Code);
    }

    [Fact]
    public async Task A_client_attestation_needs_a_pinned_provider_and_a_pop_from_the_instance_key()
    {
        var (root, provider) = Provider();
        using var instance = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var attestation = ClientAttestation.Create("https://home.example", "vnti-wallet-android", EcJwk.PublicJwk(instance), "VNTI Wallet", null, KeyAttestation.High, Now, TimeSpan.FromHours(24), provider.Credentials, provider.Chain);
        var pop = ClientAttestation.CreatePop(instance, "vnti-wallet-android", "https://node.example", Now);

        var verified = await ClientAttestation.VerifyAsync(attestation, pop, "https://node.example", [root], Now);
        Assert.Equal(("vnti-wallet-android", KeyAttestation.High), (verified.ClientId, verified.KeyStorage));

        Assert.Equal(ClientAttestation.InvalidError, (await Assert.ThrowsAsync<CredentialException>(() => ClientAttestation.VerifyAsync(attestation, pop, "https://other.example", [root], Now))).Code);
        Assert.Equal(ClientAttestation.InvalidError, (await Assert.ThrowsAsync<CredentialException>(() => ClientAttestation.VerifyAsync(attestation, pop, "https://node.example", [Provider().Root], Now))).Code);
        Assert.Equal(ClientAttestation.InvalidError, (await Assert.ThrowsAsync<CredentialException>(() => ClientAttestation.VerifyAsync(attestation, pop, "https://node.example", [root], Now.AddDays(2)))).Code);
        using var stranger = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var strangerPop = ClientAttestation.CreatePop(stranger, "vnti-wallet-android", "https://node.example", Now);
        Assert.Equal(ClientAttestation.InvalidError, (await Assert.ThrowsAsync<CredentialException>(() => ClientAttestation.VerifyAsync(attestation, strangerPop, "https://node.example", [root], Now))).Code);
    }

    [Fact]
    public async Task A_key_attestation_names_the_keys_and_their_storage()
    {
        var (root, provider) = Provider();
        using var holder = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var attestation = KeyAttestation.Create("https://home.example", [EcJwk.PublicJwk(holder)], KeyAttestation.Moderate, [], Now, TimeSpan.FromHours(24), null, provider.Credentials, provider.Chain);
        var verified = await KeyAttestation.VerifyAsync(attestation, [root], Now);
        Assert.Equal([EcJwk.Thumbprint(EcJwk.PublicJwk(holder))], verified.AttestedKeyThumbprints);
        Assert.Equal([KeyAttestation.Moderate], verified.KeyStorage);
        Assert.True(KeyAttestation.Rank(KeyAttestation.High) > KeyAttestation.Rank(KeyAttestation.Moderate));
        Assert.Equal(0, KeyAttestation.Rank(KeyAttestation.Software));

        // The proof carries it in its header and the issuer reads it back.
        var proof = Holder.CreateProof(holder, "https://node.example", "c-1", Now, attestation);
        Assert.Equal(attestation, (await CredentialVerifier.VerifyProofAsync(proof, "https://node.example", Now)).KeyAttestation);
    }

    [Fact]
    public void Android_key_attestation_is_checked_against_root_challenge_app_boot_and_revocation()
    {
        using var rootKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var root = CertificateFactory.CreateRoot(rootKey, "Test attestation root", Now.AddYears(-1), Now.AddYears(5));
        var digest = SHA256.HashData("signing certificate"u8);
        var policy = new AndroidAttestationPolicy(["tech.dalil.vnti.wallet"], [Convert.ToHexStringLower(digest)], RequireVerifiedBoot: true);
        var challenge = Encoding.UTF8.GetBytes("challenge-1");

        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var good = Chain(root, rootKey, key, AndroidKeyAttestation.EncodeKeyDescription(AndroidKeyAttestation.StrongBox, challenge, "tech.dalil.vnti.wallet", digest, true, AndroidKeyAttestation.VerifiedBoot));
        var attested = AndroidKeyAttestation.Verify(good, [root], challenge, policy);
        Assert.Equal((KeyAttestation.High, EcJwk.Thumbprint(EcJwk.PublicJwk(key))), (attested.KeyStorage, attested.Thumbprint));
        Assert.Equal(KeyAttestation.Moderate, AndroidKeyAttestation.Verify(Chain(root, rootKey, key, AndroidKeyAttestation.EncodeKeyDescription(AndroidKeyAttestation.TrustedEnvironment, challenge, "tech.dalil.vnti.wallet", digest, true, 0)), [root], challenge, policy).KeyStorage);

        void Refused(IReadOnlyList<X509Certificate2> chain, IEnumerable<X509Certificate2>? roots = null, byte[]? expected = null, Func<string, bool>? revoked = null) =>
            Assert.Equal(AndroidKeyAttestation.InvalidError, Assert.Throws<CredentialException>(() => AndroidKeyAttestation.Verify(chain, roots ?? [root], expected ?? challenge, policy, revoked)).Code);

        Refused(good, expected: Encoding.UTF8.GetBytes("challenge-2"));
        using var otherRootKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        Refused(good, roots: [CertificateFactory.CreateRoot(otherRootKey, "Other root", Now.AddYears(-1), Now.AddYears(5))]);
        Refused(good, revoked: serial => serial == AndroidKeyAttestation.SerialHex(good[0]));
        Refused(Chain(root, rootKey, key, AndroidKeyAttestation.EncodeKeyDescription(AndroidKeyAttestation.Software, challenge, "tech.dalil.vnti.wallet", digest, true, 0)));
        Refused(Chain(root, rootKey, key, AndroidKeyAttestation.EncodeKeyDescription(AndroidKeyAttestation.StrongBox, challenge, "com.example.other", digest, true, 0)));
        Refused(Chain(root, rootKey, key, AndroidKeyAttestation.EncodeKeyDescription(AndroidKeyAttestation.StrongBox, challenge, "tech.dalil.vnti.wallet", SHA256.HashData("other signer"u8), true, 0)));
        Refused(Chain(root, rootKey, key, AndroidKeyAttestation.EncodeKeyDescription(AndroidKeyAttestation.StrongBox, challenge, "tech.dalil.vnti.wallet", digest, false, 2)));
    }

    private static (X509Certificate2 Root, Vnti.Infra.Security.Tokens.IssuerCertificate Provider) Provider()
    {
        var provider = Vnti.Infra.Security.Tokens.IssuerCertificate.CreateEphemeral("https://home.example", TimeProvider.System);
        return (provider.EphemeralAnchor!, provider);
    }

    private static IReadOnlyList<X509Certificate2> Chain(X509Certificate2 root, ECDsa rootKey, ECDsa key, byte[] keyDescription)
    {
        var request = new CertificateRequest("CN=Android Keystore Key", key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509Extension(new Oid(AndroidKeyAttestation.ExtensionOid), keyDescription, false));
        var leaf = request.Create(root.SubjectName, X509SignatureGenerator.CreateForECDsa(rootKey), Now.AddDays(-1), Now.AddYears(1), RandomNumberGenerator.GetBytes(8));
        return [leaf, root];
    }
}
