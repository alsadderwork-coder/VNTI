using System.Text.Json;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Vnti.Federation;

/// <summary>
/// The verified view one process holds of its peers (ADR-002 root of trust). Each country's root
/// public key is pinned at onboarding, out of band. An entry describing a node is accepted only when
/// it is signed by the root of that node's own country; the operator root may sign only the hub's entry.
/// So the operator can publish entries but cannot add or replace a country's keys.
/// Rotation: a newer entry (later iat) replaces the one in force and may list old and new keys for an
/// overlap period; an older entry never replaces a newer one. Revocation: a signed revocation by the same
/// authority withdraws key ids for good, whatever entry carries them later.
/// </summary>
public sealed class TrustRegistry(TimeProvider timeProvider)
{
    private readonly Dictionary<string, IReadOnlyList<SecurityKey>> _pinnedRoots = new(StringComparer.Ordinal);
    private readonly Dictionary<string, TrustEntry> _entries = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Authority, string Purpose), IReadOnlyList<System.Security.Cryptography.X509Certificates.X509Certificate2>> _certificateRoots = [];
    private readonly Dictionary<string, HashSet<string>> _revoked = new(StringComparer.Ordinal);
    private readonly JsonWebTokenHandler _handler = new();
    private readonly Lock _gate = new();

    public sealed record TrustEntry(string DeploymentId, string? CountryCode, IReadOnlyList<SecurityKey> Keys, DateTimeOffset IssuedAt, DateTimeOffset NotAfter);

    /// <summary>Pins the root keys of an authority: a country code, or <see cref="FederationProtocol.OperatorAuthority"/>.</summary>
    public void PinRoot(string authority, IEnumerable<SecurityKey> rootKeys)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(authority);
        lock (_gate)
        {
            _pinnedRoots[authority] = rootKeys.ToList();
        }
    }

    /// <summary>Pins X.509 trust anchors of an authority for one purpose (<see cref="CertificatePurposes"/>), replacing earlier ones.</summary>
    public void PinCertificateRoots(string authority, string purpose, IEnumerable<System.Security.Cryptography.X509Certificates.X509Certificate2> roots)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(authority);
        ArgumentException.ThrowIfNullOrWhiteSpace(purpose);
        var list = roots.ToList();
        lock (_gate)
        {
            _certificateRoots[(authority, purpose)] = list;
        }
    }

    /// <summary>The pinned X.509 anchors of an authority for a purpose, or none.</summary>
    public IReadOnlyList<System.Security.Cryptography.X509Certificates.X509Certificate2> CertificateRootsFor(string authority, string purpose)
    {
        lock (_gate)
        {
            return _certificateRoots.TryGetValue((authority, purpose), out var roots) ? roots : [];
        }
    }

    /// <summary>Every pinned X.509 anchor for a purpose, with its authority.</summary>
    public IReadOnlyList<(string Authority, System.Security.Cryptography.X509Certificates.X509Certificate2 Root)> CertificateRootsFor(string purpose)
    {
        lock (_gate)
        {
            return _certificateRoots.Where(r => r.Key.Purpose == purpose).SelectMany(r => r.Value.Select(c => (r.Key.Authority, c))).ToList();
        }
    }

    /// <summary>Verifies and stores a signed trust entry. Returns the reason when it is rejected.</summary>
    public async Task<string?> AddSignedEntryAsync(string signedEntry)
    {
        JsonWebToken unverified;
        try
        {
            unverified = new JsonWebToken(signedEntry);
        }
        catch (ArgumentException)
        {
            return "malformed entry";
        }

        if (!unverified.TryGetPayloadValue<string>(FederationProtocol.Claims.Authority, out var authority)
            || !unverified.TryGetPayloadValue<string>(FederationProtocol.Claims.DeploymentId, out var deploymentId))
        {
            return "entry without authority or deployment";
        }

        unverified.TryGetPayloadValue<string>(FederationProtocol.Claims.Country, out var country);
        if (RootKeysFor(authority, deploymentId, country, out var rootKeys) is { } refused)
        {
            return refused;
        }

        var result = await _handler.ValidateTokenAsync(signedEntry, new TokenValidationParameters
        {
            ValidateIssuer = false,
            ValidateAudience = false,
            ValidateLifetime = true,
            RequireExpirationTime = true,
            ValidTypes = [FederationProtocol.TrustEntryType],
            ValidAlgorithms = [SecurityAlgorithms.RsaSha256, SecurityAlgorithms.EcdsaSha256],
            IssuerSigningKeys = rootKeys,
            ClockSkew = FederationProtocol.ClockSkew,
            LifetimeValidator = (notBefore, expires, _, _) => IsWithin(notBefore, expires),
        });
        if (!result.IsValid)
        {
            return "entry signature or lifetime is not valid";
        }

        var keys = ReadKeys(unverified);
        if (keys.Count == 0)
        {
            return "entry has no keys";
        }

        var issuedAt = new DateTimeOffset(unverified.IssuedAt, TimeSpan.Zero);
        lock (_gate)
        {
            if (_entries.TryGetValue(deploymentId, out var current) && current.IssuedAt > issuedAt)
            {
                return $"entry for '{deploymentId}' is older than the entry in force";
            }

            _entries[deploymentId] = new TrustEntry(deploymentId, country, keys, issuedAt, new DateTimeOffset(unverified.ValidTo, TimeSpan.Zero));
        }

        return null;
    }

    /// <summary>
    /// Verifies a signed revocation (typ vnti-trust-revocation+jwt) and withdraws its key ids from the
    /// deployment. Revocations do not expire. Returns the reason when it is rejected.
    /// </summary>
    public async Task<string?> AddSignedRevocationAsync(string signedRevocation)
    {
        JsonWebToken unverified;
        try
        {
            unverified = new JsonWebToken(signedRevocation);
        }
        catch (ArgumentException)
        {
            return "malformed revocation";
        }

        if (!unverified.TryGetPayloadValue<string>(FederationProtocol.Claims.Authority, out var authority)
            || !unverified.TryGetPayloadValue<string>(FederationProtocol.Claims.DeploymentId, out var deploymentId))
        {
            return "revocation without authority or deployment";
        }

        unverified.TryGetPayloadValue<string>(FederationProtocol.Claims.Country, out var country);
        if (RootKeysFor(authority, deploymentId, country, out var rootKeys) is { } refused)
        {
            return refused;
        }

        var result = await _handler.ValidateTokenAsync(signedRevocation, new TokenValidationParameters
        {
            ValidateIssuer = false,
            ValidateAudience = false,
            ValidateLifetime = false,
            RequireExpirationTime = false,
            ValidTypes = [FederationProtocol.TrustRevocationType],
            ValidAlgorithms = [SecurityAlgorithms.RsaSha256, SecurityAlgorithms.EcdsaSha256],
            IssuerSigningKeys = rootKeys,
        });
        if (!result.IsValid || unverified.IssuedAt == DateTime.MinValue || unverified.IssuedAt > timeProvider.GetUtcNow().UtcDateTime + FederationProtocol.ClockSkew)
        {
            return "revocation signature or iat is not valid";
        }

        if (!unverified.TryGetPayloadValue<JsonElement>(FederationProtocol.Claims.RevokedKeyIds, out var kids) || kids.ValueKind != JsonValueKind.Array || kids.GetArrayLength() == 0)
        {
            return "revocation lists no key ids";
        }

        lock (_gate)
        {
            if (!_revoked.TryGetValue(deploymentId, out var set))
            {
                _revoked[deploymentId] = set = new HashSet<string>(StringComparer.Ordinal);
            }

            foreach (var kid in kids.EnumerateArray().Select(k => k.GetString()).OfType<string>())
            {
                set.Add(kid);
            }
        }

        return null;
    }

    /// <summary>Who may sign what: a country root signs only its own node and its own traveller service (ADR-031). There is no hub.</summary>
    private string? RootKeysFor(string authority, string deploymentId, string? country, out IReadOnlyList<SecurityKey> rootKeys)
    {
        rootKeys = [];
        var expectedAuthority = country is not null && (deploymentId == FederationProtocol.NodeDeploymentId(country) || deploymentId == FederationProtocol.HomeDeploymentId(country)) ? country : null;
        if (expectedAuthority is null || expectedAuthority != authority)
        {
            return $"authority '{authority}' may not sign for '{deploymentId}'";
        }

        lock (_gate)
        {
            if (!_pinnedRoots.TryGetValue(authority, out var pinned))
            {
                return $"no pinned root for '{authority}'";
            }

            rootKeys = pinned;
        }

        return null;
    }

    /// <summary>Every deployment with a current entry: the member directory (ADR-031).</summary>
    public IReadOnlyList<string> Deployments()
    {
        lock (_gate)
        {
            var now = timeProvider.GetUtcNow();
            return _entries.Values.Where(e => e.NotAfter > now).Select(e => e.DeploymentId).OrderBy(d => d, StringComparer.Ordinal).ToList();
        }
    }

    public IReadOnlyList<SecurityKey> KeysFor(string deploymentId)
    {
        lock (_gate)
        {
            if (!_entries.TryGetValue(deploymentId, out var entry) || entry.NotAfter <= timeProvider.GetUtcNow())
            {
                return [];
            }

            return _revoked.TryGetValue(deploymentId, out var revoked)
                ? entry.Keys.Where(k => k.KeyId is null || !revoked.Contains(k.KeyId)).ToList()
                : entry.Keys;
        }
    }

    private bool IsWithin(DateTime? notBefore, DateTime? expires)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        return expires is not null
            && now <= expires.Value + FederationProtocol.ClockSkew
            && (notBefore is null || now + FederationProtocol.ClockSkew >= notBefore.Value);
    }

    private static List<SecurityKey> ReadKeys(JsonWebToken token)
    {
        if (!token.TryGetPayloadValue<JsonElement>(FederationProtocol.Claims.Keys, out var keysElement)
            || keysElement.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return keysElement.EnumerateArray()
            .Select(k => (SecurityKey)new JsonWebKey(k.GetRawText()))
            .ToList();
    }
}
