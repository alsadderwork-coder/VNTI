using System.Text.Json;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Vnti.Federation;

/// <summary>
/// The verified view one process holds of its peers (ADR-002 root of trust). Each country's root
/// public key is pinned at onboarding, out of band. An entry describing a node is accepted only when
/// it is signed by the root of that node's own country; the operator root may sign only the hub's entry.
/// So the operator can publish entries but cannot add or replace a country's keys.
/// </summary>
public sealed class TrustRegistry(TimeProvider timeProvider)
{
    private readonly Dictionary<string, IReadOnlyList<SecurityKey>> _pinnedRoots = new(StringComparer.Ordinal);
    private readonly Dictionary<string, TrustEntry> _entries = new(StringComparer.Ordinal);
    private readonly JsonWebTokenHandler _handler = new();
    private readonly Lock _gate = new();

    public sealed record TrustEntry(string DeploymentId, string? CountryCode, IReadOnlyList<SecurityKey> Keys, DateTimeOffset NotAfter);

    /// <summary>Pins the root keys of an authority: a country code, or <see cref="FederationProtocol.OperatorAuthority"/>.</summary>
    public void PinRoot(string authority, IEnumerable<SecurityKey> rootKeys)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(authority);
        lock (_gate)
        {
            _pinnedRoots[authority] = rootKeys.ToList();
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

        // Who may sign what: a country root signs only its own node; the operator signs only the hub.
        var expectedAuthority = deploymentId == FederationProtocol.HubDeploymentId
            ? FederationProtocol.OperatorAuthority
            : country is not null && deploymentId == FederationProtocol.NodeDeploymentId(country) ? country : null;
        if (expectedAuthority is null || expectedAuthority != authority)
        {
            return $"authority '{authority}' may not sign an entry for '{deploymentId}'";
        }

        IReadOnlyList<SecurityKey>? rootKeys;
        lock (_gate)
        {
            _pinnedRoots.TryGetValue(authority, out rootKeys);
        }

        if (rootKeys is null)
        {
            return $"no pinned root for '{authority}'";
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

        lock (_gate)
        {
            _entries[deploymentId] = new TrustEntry(deploymentId, country, keys, new DateTimeOffset(unverified.ValidTo, TimeSpan.Zero));
        }

        return null;
    }

    public IReadOnlyList<SecurityKey> KeysFor(string deploymentId)
    {
        lock (_gate)
        {
            return _entries.TryGetValue(deploymentId, out var entry) && entry.NotAfter > timeProvider.GetUtcNow()
                ? entry.Keys
                : [];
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
