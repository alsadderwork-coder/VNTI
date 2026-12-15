using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.IdentityModel.Tokens;

namespace Vnti.Federation;

/// <summary>
/// The published trust material a deployment loads at start (ADR-002): pinned root public keys per
/// authority and the signed trust entries. Public data only. Root keys are pinned from this file in
/// the pilot; in production they are pinned out of band at onboarding and the entries are fetched.
/// </summary>
public sealed record TrustBundle(
    [property: JsonPropertyName("roots")] IReadOnlyList<TrustBundle.Root> Roots,
    [property: JsonPropertyName("entries")] IReadOnlyList<string> Entries,
    [property: JsonPropertyName("revocations")] IReadOnlyList<string>? Revocations = null)
{
    public sealed record Root(
        [property: JsonPropertyName("authority")] string Authority,
        [property: JsonPropertyName("keys")] IReadOnlyList<JsonElement> Keys);

    /// <summary>Pins this file's roots. Used for the bundle in the pilot, or for a deployment's own pinned-roots file.</summary>
    public void PinRootsInto(TrustRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        foreach (var root in Roots)
        {
            registry.PinRoot(root.Authority, root.Keys.Select(k => (SecurityKey)new JsonWebKey(k.GetRawText())));
        }
    }

    public static TrustBundle Parse(string json) =>
        JsonSerializer.Deserialize<TrustBundle>(json) ?? throw new JsonException("Empty trust bundle.");

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    public string ToJson() => JsonSerializer.Serialize(this, Indented);

    /// <summary>Pins the roots, applies revocations, then adds every entry. Returns the rejection reasons; an empty list means everything was accepted.</summary>
    /// <param name="pinRoots">
    /// False when the deployment pins roots from its own file (Federation:PinnedRootsPath): the bundle's roots
    /// are then ignored, so whoever distributes the bundle cannot substitute a country's root.
    /// </param>
    public async Task<IReadOnlyList<string>> LoadIntoAsync(TrustRegistry registry, bool pinRoots = true)
    {
        ArgumentNullException.ThrowIfNull(registry);
        if (pinRoots)
        {
            PinRootsInto(registry);
        }

        var problems = new List<string>();
        foreach (var revocation in Revocations ?? [])
        {
            var problem = await registry.AddSignedRevocationAsync(revocation);
            if (problem is not null)
            {
                problems.Add(problem);
            }
        }

        foreach (var entry in Entries)
        {
            var problem = await registry.AddSignedEntryAsync(entry);
            if (problem is not null)
            {
                problems.Add(problem);
            }
        }

        return problems;
    }
}
