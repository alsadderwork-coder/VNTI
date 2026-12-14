using System.Security.Cryptography;
using System.Text;

namespace Vnti.Infra.Security;

/// <summary>
/// Field-level protection for personal data at rest (SRS 10.2, ADR-015). AES-256-GCM with a random
/// nonce per value; the key id is part of the value so keys can rotate. Lookup values are keyed
/// HMAC-SHA256 over a normalised input, for exact matching without decrypting.
/// Keys come from configuration (a secrets file or a KMS in production), never from code.
/// </summary>
public sealed class FieldProtector
{
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private readonly string _keyId;
    private readonly byte[] _encryptionKey;
    private readonly byte[] _lookupKey;

    public FieldProtector(string keyId, byte[] encryptionKey, byte[] lookupKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(keyId);
        if (keyId.Contains(':', StringComparison.Ordinal))
        {
            throw new ArgumentException("Key id may not contain ':'.", nameof(keyId));
        }

        if (encryptionKey is not { Length: 32 } || lookupKey is not { Length: 32 })
        {
            throw new ArgumentException("Field encryption and lookup keys must be 32 bytes.");
        }

        _keyId = keyId;
        _encryptionKey = encryptionKey;
        _lookupKey = lookupKey;
    }

    public static FieldProtector FromBase64(string keyId, string encryptionKey, string lookupKey) =>
        new(keyId, Convert.FromBase64String(encryptionKey), Convert.FromBase64String(lookupKey));

    public string Protect(string plaintext)
    {
        ArgumentNullException.ThrowIfNull(plaintext);
        var data = Encoding.UTF8.GetBytes(plaintext);
        var buffer = new byte[NonceSize + data.Length + TagSize];
        var nonce = buffer.AsSpan(0, NonceSize);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(_encryptionKey, TagSize);
        aes.Encrypt(nonce, data, buffer.AsSpan(NonceSize, data.Length), buffer.AsSpan(NonceSize + data.Length), Encoding.ASCII.GetBytes(_keyId));
        return $"v1:{_keyId}:{Convert.ToBase64String(buffer)}";
    }

    public string Unprotect(string protectedValue)
    {
        ArgumentException.ThrowIfNullOrEmpty(protectedValue);
        var parts = protectedValue.Split(':', 3);
        if (parts.Length != 3 || parts[0] != "v1")
        {
            throw new CryptographicException("Unknown protected value format.");
        }

        if (parts[1] != _keyId)
        {
            throw new CryptographicException($"Protected with key '{parts[1]}', which this process does not hold.");
        }

        var buffer = Convert.FromBase64String(parts[2]);
        if (buffer.Length < NonceSize + TagSize)
        {
            throw new CryptographicException("Protected value is truncated.");
        }

        var length = buffer.Length - NonceSize - TagSize;
        var plaintext = new byte[length];
        using var aes = new AesGcm(_encryptionKey, TagSize);
        aes.Decrypt(buffer.AsSpan(0, NonceSize), buffer.AsSpan(NonceSize, length), buffer.AsSpan(NonceSize + length), plaintext, Encoding.ASCII.GetBytes(_keyId));
        return Encoding.UTF8.GetString(plaintext);
    }

    public string? ProtectOptional(string? plaintext) => plaintext is null ? null : Protect(plaintext);

    public string? UnprotectOptional(string? protectedValue) => protectedValue is null ? null : Unprotect(protectedValue);

    /// <summary>Keyed HMAC of a normalised value (upper case, no spaces or separators).</summary>
    public string Lookup(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var normalised = new string(value.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
        return Convert.ToHexStringLower(HMACSHA256.HashData(_lookupKey, Encoding.UTF8.GetBytes(normalised)));
    }
}
