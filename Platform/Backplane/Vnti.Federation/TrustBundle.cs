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
    [property: JsonPropertyName("entries")] IReadOnlyList<string> Entries)
{
    public sealed record Root(
        [property: JsonPropertyName("authority")] string Authority,
        [property: JsonPropertyName("keys")] IReadOnlyList<JsonElement> Keys);

    public static TrustBundle Parse(string json) =>
        JsonSerializer.Deserialize<TrustBundle>(json) ?? throw new JsonException("Empty trust bundle.");

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    public string ToJson() => JsonSerializer.Serialize(this, Indented);

    /// <summary>Pins the roots and adds every entry. Returns the rejection reasons; an empty list means all entries were accepted.</summary>
    public async Task<IReadOnlyList<string>> LoadIntoAsync(TrustRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        foreach (var root in Roots)
        {
            registry.PinRoot(root.Authority, root.Keys.Select(k => (SecurityKey)new JsonWebKey(k.GetRawText())));
        }

        var problems = new List<string>();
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
