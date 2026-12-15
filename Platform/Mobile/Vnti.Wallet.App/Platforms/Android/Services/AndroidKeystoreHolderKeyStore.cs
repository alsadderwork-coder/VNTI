using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Android.Content.PM;
using Android.Security.Keystore;
using Java.Security;
using Java.Security.Spec;
using Vnti.Wallet.Core;

namespace Vnti.Wallet.App.Droid;

/// <summary>
/// Holder and wallet instance keys in the Android Keystore (ADR-027): P-256, generated in StrongBox when the
/// phone has one and in the TEE otherwise, never exportable. With the wallet provider's challenge the key gets
/// a Keystore attestation chain that the home service verifies against Google's roots. Replaces the SecureStorage
/// software keys of ADR-026 on Android.
/// </summary>
public sealed class AndroidKeystoreHolderKeyStore : IHolderKeyStore
{
    private const string Provider = "AndroidKeyStore";
    private const string Prefix = "vnti.holder.";

    public Task<ECDsa> CreateAsync(string keyId, string? attestationChallenge, CancellationToken ct) => Task.Run<ECDsa>(() =>
    {
        var alias = Prefix + keyId;
        if (Store().ContainsAlias(alias))
        {
            throw new WalletException("key_exists", $"a holder key named {keyId} exists");
        }

        var strongBox = OperatingSystem.IsAndroidVersionAtLeast(28) && Platform.AppContext.PackageManager!.HasSystemFeature(PackageManager.FeatureStrongboxKeystore);
        try
        {
            Generate(alias, attestationChallenge, strongBox);
        }
        catch (Exception e) when (strongBox && e is StrongBoxUnavailableException or ProviderException)
        {
            Generate(alias, attestationChallenge, strongBox: false);
        }

        return new KeystoreECDsa(alias);
    }, ct);

    public Task<IReadOnlyList<byte[]>?> AttestationChainAsync(string keyId, CancellationToken ct) => Task.Run<IReadOnlyList<byte[]>?>(() =>
    {
        var chain = Store().GetCertificateChain(Prefix + keyId);
        return chain is { Length: > 1 } ? chain.Select(c => c.GetEncoded()!).ToList() : null;
    }, ct);

    public Task<ECDsa> GetAsync(string keyId, CancellationToken ct) => Task.Run<ECDsa>(() =>
        Store().ContainsAlias(Prefix + keyId) ? new KeystoreECDsa(Prefix + keyId) : throw new WalletException("key_missing", $"no holder key named {keyId}"), ct);

    public Task DeleteAsync(string keyId, CancellationToken ct) => Task.Run(() =>
    {
        var store = Store();
        if (store.ContainsAlias(Prefix + keyId))
        {
            store.DeleteEntry(Prefix + keyId);
        }
    }, ct);

    internal static KeyStore Store()
    {
        var store = KeyStore.GetInstance(Provider)!;
        store.Load(null);
        return store;
    }

    private static void Generate(string alias, string? challenge, bool strongBox)
    {
        var builder = new KeyGenParameterSpec.Builder(alias, KeyStorePurpose.Sign | KeyStorePurpose.Verify)
            .SetAlgorithmParameterSpec(new ECGenParameterSpec("secp256r1"))!
            // StrongBox implements SHA-256 only; TEE keys also allow signing a precomputed hash.
            .SetDigests(strongBox ? [KeyProperties.DigestSha256] : [KeyProperties.DigestSha256, KeyProperties.DigestNone])!;
        if (challenge is not null)
        {
            builder.SetAttestationChallenge(System.Text.Encoding.UTF8.GetBytes(challenge));
        }

        if (strongBox && OperatingSystem.IsAndroidVersionAtLeast(28))
        {
            builder.SetIsStrongBoxBacked(true);
        }

        var generator = KeyPairGenerator.GetInstance(KeyProperties.KeyAlgorithmEc, Provider)!;
        generator.Initialize(builder.Build());
        generator.GenerateKeyPair();
    }
}

/// <summary>
/// An ECDsa whose private key stays in the Android Keystore. Data is signed with SHA256withECDSA inside the
/// keystore; a precomputed hash with NONEwithECDSA (TEE keys only). Signatures are converted from DER to the
/// IEEE P1363 r||s form that .NET and JOSE use.
/// </summary>
internal sealed class KeystoreECDsa : ECDsa
{
    private readonly string _alias;
    private readonly ECDsa _public;

    public KeystoreECDsa(string alias)
    {
        _alias = alias;
        var certificate = AndroidKeystoreHolderKeyStore.Store().GetCertificate(alias) ?? throw new CryptographicException("keystore entry has no certificate");
        using var x509 = X509CertificateLoader.LoadCertificate(certificate.GetEncoded()!);
        _public = x509.GetECDsaPublicKey() ?? throw new CryptographicException("keystore key is not an EC key");
        KeySizeValue = 256;
        LegalKeySizesValue = [new KeySizes(256, 256, 0)];
    }

    public override ECParameters ExportParameters(bool includePrivateParameters) =>
        includePrivateParameters ? throw new CryptographicException("a keystore key cannot be exported") : _public.ExportParameters(false);

    public override ECParameters ExportExplicitParameters(bool includePrivateParameters) =>
        includePrivateParameters ? throw new CryptographicException("a keystore key cannot be exported") : _public.ExportExplicitParameters(false);

    public override void ImportParameters(ECParameters parameters) => throw new NotSupportedException();

    public override void GenerateKey(ECCurve curve) => throw new NotSupportedException();

    public override byte[] SignHash(byte[] hash) => Sign("NONEwithECDSA", hash);

    public override bool VerifyHash(byte[] hash, byte[] signature) => _public.VerifyHash(hash, signature);

    public override byte[] SignData(byte[] data, int offset, int count, HashAlgorithmName hashAlgorithm) =>
        hashAlgorithm == HashAlgorithmName.SHA256 ? Sign("SHA256withECDSA", data.AsSpan(offset, count).ToArray()) : base.SignData(data, offset, count, hashAlgorithm);

    protected override byte[] SignDataCore(ReadOnlySpan<byte> data, HashAlgorithmName hashAlgorithm, DSASignatureFormat signatureFormat)
    {
        if (hashAlgorithm != HashAlgorithmName.SHA256)
        {
            return base.SignDataCore(data, hashAlgorithm, signatureFormat);
        }

        var p1363 = Sign("SHA256withECDSA", data.ToArray());
        return signatureFormat == DSASignatureFormat.IeeeP1363FixedFieldConcatenation ? p1363 : ToDer(p1363);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _public.Dispose();
        }

        base.Dispose(disposing);
    }

    private byte[] Sign(string algorithm, byte[] input)
    {
        var key = AndroidKeystoreHolderKeyStore.Store().GetKey(_alias, null) as IPrivateKey ?? throw new CryptographicException("keystore key missing");
        var signature = Java.Security.Signature.GetInstance(algorithm)!;
        signature.InitSign(key);
        signature.Update(input);
        return FromDer(signature.Sign()!);
    }

    private static byte[] FromDer(byte[] der)
    {
        var sequence = new AsnReader(der, AsnEncodingRules.DER).ReadSequence();
        var r = sequence.ReadIntegerBytes().Span;
        var s = sequence.ReadIntegerBytes().Span;
        var output = new byte[64];
        Fit(r, output.AsSpan(0, 32));
        Fit(s, output.AsSpan(32, 32));
        return output;

        static void Fit(ReadOnlySpan<byte> value, Span<byte> target)
        {
            value = value.TrimStart((byte)0);
            value.CopyTo(target[(32 - value.Length)..]);
        }
    }

    private static byte[] ToDer(byte[] p1363)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            writer.WriteIntegerUnsigned(p1363.AsSpan(0, 32));
            writer.WriteIntegerUnsigned(p1363.AsSpan(32, 32));
        }

        return writer.Encode();
    }
}
