using System.Security.Cryptography;
using System.Text.Json;
using Vnti.Wallet.Core;

namespace Vnti.Wallet.App.Services;

/// <summary>
/// Holder keys in MAUI SecureStorage (Android: EncryptedSharedPreferences with a Keystore key; iOS: Keychain).
/// The P-256 private key is a software key protected at rest, not a non-exportable hardware key: .NET's ECDsa
/// cannot sign with an Android Keystore or Secure Enclave key (ADR-026 assumption A26).
/// </summary>
public sealed class SecureStorageHolderKeyStore : IHolderKeyStore
{
    private const string Prefix = "vnti.holder-key.";

    public Task<IReadOnlyList<byte[]>?> AttestationChainAsync(string keyId, CancellationToken ct) => Task.FromResult<IReadOnlyList<byte[]>?>(null);

    public async Task<ECDsa> CreateAsync(string keyId, string? attestationChallenge, CancellationToken ct)
    {
        if (await SecureStorage.Default.GetAsync(Prefix + keyId) is not null)
        {
            throw new WalletException("key_exists", $"a holder key named {keyId} exists");
        }

        var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        await SecureStorage.Default.SetAsync(Prefix + keyId, Convert.ToBase64String(key.ExportPkcs8PrivateKey()));
        return key;
    }

    public async Task<ECDsa> GetAsync(string keyId, CancellationToken ct)
    {
        var stored = await SecureStorage.Default.GetAsync(Prefix + keyId) ?? throw new WalletException("key_missing", $"no holder key named {keyId}");
        var key = ECDsa.Create();
        key.ImportPkcs8PrivateKey(Convert.FromBase64String(stored), out _);
        return key;
    }

    public Task DeleteAsync(string keyId, CancellationToken ct)
    {
        SecureStorage.Default.Remove(Prefix + keyId);
        return Task.CompletedTask;
    }
}

/// <summary>Credentials in SecureStorage: one entry per credential and an index of ids.</summary>
public sealed class SecureStorageCredentialStore : ICredentialStore
{
    private const string IndexKey = "vnti.credential-index";
    private const string Prefix = "vnti.credential.";
    private readonly SemaphoreSlim _lock = new(1, 1);

    public async Task SaveAsync(StoredCredential credential, CancellationToken ct)
    {
        await _lock.WaitAsync(ct);
        try
        {
            await SecureStorage.Default.SetAsync(Prefix + credential.Id, JsonSerializer.Serialize(credential));
            var ids = await IdsAsync();
            if (!ids.Contains(credential.Id))
            {
                ids.Add(credential.Id);
                await SecureStorage.Default.SetAsync(IndexKey, JsonSerializer.Serialize(ids));
            }
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<IReadOnlyList<StoredCredential>> ListAsync(CancellationToken ct)
    {
        await _lock.WaitAsync(ct);
        try
        {
            var list = new List<StoredCredential>();
            foreach (var id in await IdsAsync())
            {
                if (await SecureStorage.Default.GetAsync(Prefix + id) is { } json && JsonSerializer.Deserialize<StoredCredential>(json) is { } credential)
                {
                    list.Add(credential);
                }
            }

            return list;
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        await _lock.WaitAsync(ct);
        try
        {
            SecureStorage.Default.Remove(Prefix + id);
            var ids = await IdsAsync();
            ids.Remove(id);
            await SecureStorage.Default.SetAsync(IndexKey, JsonSerializer.Serialize(ids));
        }
        finally
        {
            _lock.Release();
        }
    }

    private static async Task<List<Guid>> IdsAsync() =>
        await SecureStorage.Default.GetAsync(IndexKey) is { } json ? JsonSerializer.Deserialize<List<Guid>>(json) ?? [] : [];
}
