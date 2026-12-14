using System.Security.Cryptography;
using Microsoft.IdentityModel.Tokens;

namespace Vnti.Infrastructure.Security.Tokens;

/// <summary>
/// The RS256 signing keys of one deployment issuer (ADR-020 item 5). One active key signs; keys
/// retired by rotation stay published and accepted until every token they signed has expired.
/// Key ids are RFC 7638 JWK thumbprints. Private keys never leave this object; JWKS output is built
/// from the public parameters only.
/// </summary>
public sealed class SigningKeyRing
{
    public const int MinimumKeySizeBits = 3072;

    private readonly Lock _gate = new();
    private readonly TimeProvider _timeProvider;
    private readonly TimeSpan _retentionAfterRetirement;
    private List<Entry> _entries = [];

    public SigningKeyRing(RSA initialKey, TimeSpan retentionAfterRetirement, TimeProvider timeProvider)
    {
        _timeProvider = timeProvider;
        _retentionAfterRetirement = retentionAfterRetirement;
        _entries.Add(new Entry(CreateSecurityKey(initialKey), RetiredAt: null));
    }

    public static SigningKeyRing CreateEphemeral(TimeSpan retentionAfterRetirement, TimeProvider timeProvider) =>
        new(RSA.Create(MinimumKeySizeBits), retentionAfterRetirement, timeProvider);

    public RsaSecurityKey ActiveKey
    {
        get
        {
            lock (_gate)
            {
                return _entries.Single(e => e.RetiredAt is null).Key;
            }
        }
    }

    /// <summary>Keys that may verify tokens now: the active key and retired keys still inside retention.</summary>
    public IReadOnlyList<RsaSecurityKey> VerificationKeys
    {
        get
        {
            var now = _timeProvider.GetUtcNow();
            lock (_gate)
            {
                _entries = _entries.Where(e => e.RetiredAt is null || e.RetiredAt.Value + _retentionAfterRetirement > now).ToList();
                return _entries.Select(e => e.Key).ToList();
            }
        }
    }

    /// <summary>Makes <paramref name="newKey"/> the active key and retires the current one.</summary>
    public string Rotate(RSA newKey)
    {
        var key = CreateSecurityKey(newKey);
        var now = _timeProvider.GetUtcNow();
        lock (_gate)
        {
            _entries = _entries
                .Select(e => e.RetiredAt is null ? e with { RetiredAt = now } : e)
                .Append(new Entry(key, RetiredAt: null))
                .ToList();
        }

        return key.KeyId;
    }

    private static RsaSecurityKey CreateSecurityKey(RSA rsa)
    {
        if (rsa.KeySize < MinimumKeySizeBits)
        {
            throw new ArgumentException($"RSA signing keys must be at least {MinimumKeySizeBits} bits.", nameof(rsa));
        }

        var key = new RsaSecurityKey(rsa);
        var publicJwk = JsonWebKeyConverter.ConvertFromRSASecurityKey(new RsaSecurityKey(rsa.ExportParameters(false)));
        key.KeyId = Base64UrlEncoder.Encode(publicJwk.ComputeJwkThumbprint());
        return key;
    }

    private sealed record Entry(RsaSecurityKey Key, DateTimeOffset? RetiredAt);
}
