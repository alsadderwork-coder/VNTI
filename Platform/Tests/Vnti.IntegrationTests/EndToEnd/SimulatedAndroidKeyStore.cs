using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Vnti.Contracts.Credentials;
using Vnti.Wallet.Core;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// A simulated Android Keystore: StrongBox keys with an attestation chain under the development Android
/// attestation root (ADR-027), as a real phone produces under Google's root. Synthetic; tests only.
/// </summary>
internal sealed class SimulatedAndroidKeyStore(string rootKeyPemPath, string rootCertificatePath, string packageName = "tech.dalil.vnti.wallet") : IHolderKeyStore
{
    private readonly InMemoryHolderKeyStore _keys = new();
    private readonly ConcurrentDictionary<string, IReadOnlyList<byte[]>> _chains = new(StringComparer.Ordinal);

    public async Task<ECDsa> CreateAsync(string keyId, string? attestationChallenge, CancellationToken ct)
    {
        var key = await _keys.CreateAsync(keyId, null, ct);
        if (attestationChallenge is not null)
        {
            using var rootKey = ECDsa.Create();
            rootKey.ImportFromPem(File.ReadAllText(rootKeyPemPath));
            var root = X509Trust.ReadPem(File.ReadAllText(rootCertificatePath))[0];
            var request = new CertificateRequest("CN=Android Keystore Key", key, HashAlgorithmName.SHA256);
            request.CertificateExtensions.Add(new X509Extension(
                new Oid(AndroidKeyAttestation.ExtensionOid),
                AndroidKeyAttestation.EncodeKeyDescription(AndroidKeyAttestation.StrongBox, Encoding.UTF8.GetBytes(attestationChallenge), packageName, SHA256.HashData("synthetic signing certificate"u8), deviceLocked: true, AndroidKeyAttestation.VerifiedBoot),
                critical: false));
            var now = DateTimeOffset.UtcNow;
            using var leaf = request.Create(root.SubjectName, X509SignatureGenerator.CreateForECDsa(rootKey), now.AddMinutes(-5), now.AddYears(1), RandomNumberGenerator.GetBytes(8));
            _chains[keyId] = [leaf.RawData, root.RawData];
        }

        return key;
    }

    public Task<IReadOnlyList<byte[]>?> AttestationChainAsync(string keyId, CancellationToken ct) =>
        Task.FromResult(_chains.TryGetValue(keyId, out var chain) ? chain : null);

    public Task<ECDsa> GetAsync(string keyId, CancellationToken ct) => _keys.GetAsync(keyId, ct);

    public Task DeleteAsync(string keyId, CancellationToken ct)
    {
        _chains.TryRemove(keyId, out _);
        return _keys.DeleteAsync(keyId, ct);
    }
}
