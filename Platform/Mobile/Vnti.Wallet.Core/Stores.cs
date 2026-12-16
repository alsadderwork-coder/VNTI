using System.Collections.Concurrent;
using System.Security.Cryptography;

namespace Vnti.Wallet.Core;

/// <summary>A credential the wallet holds, with the id of the holder key it is bound to.</summary>
public sealed record StoredCredential(
    Guid Id,
    string Issuer,
    string Vct,
    string SdJwt,
    string KeyId,
    DateTimeOffset ReceivedAt,
    DateTimeOffset? ValidUntil,
    IReadOnlyList<string> DisclosableClaims);

/// <summary>
/// Holder and wallet instance keys (P-256). Each credential gets its own key, so two destinations cannot link a
/// traveller by key. The Android implementation keeps keys in the Android Keystore (StrongBox when present) and
/// returns an <see cref="ECDsa"/> that signs inside the keystore; the caller disposes the returned key.
/// </summary>
public interface IHolderKeyStore
{
    /// <summary>Creates a key; with a challenge, a keystore that supports it binds the challenge into the key's attestation.</summary>
    Task<ECDsa> CreateAsync(string keyId, string? attestationChallenge, CancellationToken ct);

    /// <summary>The key's attestation certificate chain (leaf first, DER), or null for a key without hardware attestation.</summary>
    Task<IReadOnlyList<byte[]>?> AttestationChainAsync(string keyId, CancellationToken ct);

    Task<ECDsa> GetAsync(string keyId, CancellationToken ct);

    Task DeleteAsync(string keyId, CancellationToken ct);
}

public interface ICredentialStore
{
    Task SaveAsync(StoredCredential credential, CancellationToken ct);

    Task<IReadOnlyList<StoredCredential>> ListAsync(CancellationToken ct);

    Task DeleteAsync(Guid id, CancellationToken ct);
}

/// <summary>Keys held in memory (tests and development). Keys are kept as PKCS#8 bytes, so callers own what they get.</summary>
public sealed class InMemoryHolderKeyStore : IHolderKeyStore
{
    private readonly ConcurrentDictionary<string, byte[]> _keys = new(StringComparer.Ordinal);

    public Task<IReadOnlyList<byte[]>?> AttestationChainAsync(string keyId, CancellationToken ct) => Task.FromResult<IReadOnlyList<byte[]>?>(null);

    public Task<ECDsa> CreateAsync(string keyId, string? attestationChallenge, CancellationToken ct)
    {
        var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        if (!_keys.TryAdd(keyId, key.ExportPkcs8PrivateKey()))
        {
            key.Dispose();
            throw new WalletException("key_exists", $"a holder key named {keyId} exists");
        }

        return Task.FromResult(key);
    }

    public Task<ECDsa> GetAsync(string keyId, CancellationToken ct)
    {
        if (!_keys.TryGetValue(keyId, out var pkcs8))
        {
            throw new WalletException("key_missing", $"no holder key named {keyId}");
        }

        var key = ECDsa.Create();
        key.ImportPkcs8PrivateKey(pkcs8, out _);
        return Task.FromResult(key);
    }

    public Task DeleteAsync(string keyId, CancellationToken ct)
    {
        _keys.TryRemove(keyId, out _);
        return Task.CompletedTask;
    }
}

public sealed class InMemoryCredentialStore : ICredentialStore
{
    private readonly ConcurrentDictionary<Guid, StoredCredential> _credentials = new();

    public Task SaveAsync(StoredCredential credential, CancellationToken ct)
    {
        _credentials[credential.Id] = credential;
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<StoredCredential>> ListAsync(CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<StoredCredential>>(_credentials.Values.OrderBy(c => c.ReceivedAt).ToList());

    public Task DeleteAsync(Guid id, CancellationToken ct)
    {
        _credentials.TryRemove(id, out _);
        return Task.CompletedTask;
    }
}
