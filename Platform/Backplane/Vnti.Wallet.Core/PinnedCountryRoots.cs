using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Vnti.Wallet.Core;

/// <summary>
/// Country root keys built into the app (O13, ADR-037). A destination's key for sealed answers reaches the app from the
/// traveller's home service; the app accepts it only when it is in the destination node's trust entry signed by that
/// destination's own root, which the home service cannot forge. The file has the trust bundle's "roots" shape and
/// carries public keys only. Checks mirror the server's trust registry (same entry type, claims and authority rule).
/// </summary>
public sealed class PinnedCountryRoots
{
    private const string EntryType = "vnti-trust+jwt";
    private static readonly TimeSpan ClockSkew = TimeSpan.FromSeconds(30);
    private readonly Dictionary<string, IReadOnlyList<SecurityKey>> _roots;
    private readonly JsonWebTokenHandler _handler = new();

    private PinnedCountryRoots(Dictionary<string, IReadOnlyList<SecurityKey>> roots) => _roots = roots;

    /// <summary>True when the build carries at least one country root.</summary>
    public bool Any => _roots.Count > 0;

    public IReadOnlyCollection<string> Countries => _roots.Keys;

    /// <summary>Reads <c>{"roots":[{"authority":"JM","keys":[jwk,...]}]}</c>; the operator's root is ignored (it may not sign a node's entry).</summary>
    public static PinnedCountryRoots Parse(string json)
    {
        var roots = new Dictionary<string, IReadOnlyList<SecurityKey>>(StringComparer.Ordinal);
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.TryGetProperty("roots", out var list) && list.ValueKind == JsonValueKind.Array)
        {
            foreach (var root in list.EnumerateArray())
            {
                var authority = root.TryGetProperty("authority", out var a) ? a.GetString() : null;
                if (authority is not { Length: 2 } || !root.TryGetProperty("keys", out var keys) || keys.ValueKind != JsonValueKind.Array)
                {
                    continue;
                }

                roots[authority] = keys.EnumerateArray().Select(k => (SecurityKey)new JsonWebKey(k.GetRawText())).ToList();
            }
        }

        return new PinnedCountryRoots(roots);
    }

    public static PinnedCountryRoots Empty { get; } = new([]);

    /// <summary>
    /// Returns the destination's answer key as its root-signed entry states it. Throws when the entry is not signed by
    /// the pinned root of <paramref name="country"/>, is not that country's node entry, has expired, or does not hold
    /// the key the home service served.
    /// </summary>
    public async Task<JsonObject> VerifyAnswerKeyAsync(string country, JsonObject servedJwk, string signedEntry, DateTimeOffset now)
    {
        if (!_roots.TryGetValue(country, out var rootKeys))
        {
            throw new WalletException("unpinned_country", $"this app has no root for {country}; the answers cannot be sealed safely");
        }

        JsonWebToken token;
        try
        {
            token = new JsonWebToken(signedEntry);
        }
        catch (ArgumentException)
        {
            throw new WalletException("invalid_trust_entry", "the destination's trust entry is malformed");
        }

        var node = $"node:{country}";
        if (!token.TryGetPayloadValue<string>("vnti_authority", out var authority) || authority != country
            || !token.TryGetPayloadValue<string>("vnti_deployment", out var deployment) || deployment != node
            || !token.TryGetPayloadValue<string>("vnti_country", out var entryCountry) || entryCountry != country)
        {
            throw new WalletException("invalid_trust_entry", $"the trust entry is not {country}'s own node entry");
        }

        var result = await _handler.ValidateTokenAsync(signedEntry, new TokenValidationParameters
        {
            ValidateIssuer = false,
            ValidateAudience = false,
            ValidateLifetime = true,
            RequireExpirationTime = true,
            ValidTypes = [EntryType],
            ValidAlgorithms = [SecurityAlgorithms.RsaSha256, SecurityAlgorithms.EcdsaSha256],
            IssuerSigningKeys = rootKeys,
            ClockSkew = ClockSkew,
            LifetimeValidator = (notBefore, expires, _, _) =>
                (notBefore is null || notBefore.Value - ClockSkew <= now.UtcDateTime) && expires is { } e && e + ClockSkew > now.UtcDateTime,
        });
        if (!result.IsValid)
        {
            throw new WalletException("invalid_trust_entry", $"{country}'s trust entry is not signed by its root or has expired");
        }

        if (!token.TryGetPayloadValue<JsonElement>("vnti_keys", out var keys) || keys.ValueKind != JsonValueKind.Array)
        {
            throw new WalletException("invalid_trust_entry", "the trust entry lists no keys");
        }

        var x = servedJwk["x"]?.GetValue<string>();
        var y = servedJwk["y"]?.GetValue<string>();
        foreach (var key in keys.EnumerateArray())
        {
            if (key.TryGetProperty("use", out var use) && use.GetString() == "enc"
                && key.TryGetProperty("crv", out var crv) && crv.GetString() == "P-256"
                && key.TryGetProperty("x", out var kx) && kx.GetString() == x
                && key.TryGetProperty("y", out var ky) && ky.GetString() == y)
            {
                return JsonNode.Parse(key.GetRawText())!.AsObject();
            }
        }

        throw new WalletException("answer_key_mismatch", $"the key the home service gave for {country} is not in {country}'s signed entry");
    }
}
