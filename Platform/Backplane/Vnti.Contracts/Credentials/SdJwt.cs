using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Vnti.Contracts.Credentials;

/// <summary>One object-property disclosure (RFC 9901 section 4.2.1): base64url of [salt, name, value].</summary>
public sealed record Disclosure(string Encoded, string Name, JsonNode? Value)
{
    public string Digest => SdJwt.Digest(Encoded);

    public static Disclosure Create(string name, JsonNode? value)
    {
        var salt = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(16));
        var array = new JsonArray(salt, name, value?.DeepClone());
        return new Disclosure(Base64UrlEncoder.Encode(Encoding.UTF8.GetBytes(array.ToJsonString())), name, value);
    }

    public static Disclosure Parse(string encoded)
    {
        JsonArray array;
        try
        {
            array = JsonNode.Parse(Base64UrlEncoder.DecodeBytes(encoded)) as JsonArray ?? throw new FormatException();
        }
        catch (Exception e) when (e is FormatException or JsonException)
        {
            throw new CredentialException("invalid_credential", "a disclosure is not valid base64url JSON");
        }

        // Array-element disclosures (two elements) are not used by VNTI credentials.
        if (array.Count != 3 || array[1]?.GetValueKind() != JsonValueKind.String)
        {
            throw new CredentialException("invalid_credential", "only object-property disclosures are supported");
        }

        return new Disclosure(encoded, array[1]!.GetValue<string>(), array[2]?.DeepClone());
    }
}

/// <summary>The parts of a compact SD-JWT: issuer-signed JWT, disclosures and an optional Key Binding JWT (RFC 9901 section 4).</summary>
public sealed record SdJwtParts(string IssuerJwt, IReadOnlyList<string> Disclosures, string? KeyBindingJwt)
{
    /// <summary>The SD-JWT without the KB-JWT, ending in "~": the input of sd_hash (RFC 9901 section 4.3.1).</summary>
    public string WithoutKeyBinding => IssuerJwt + "~" + string.Concat(Disclosures.Select(d => d + "~"));

    public static SdJwtParts Parse(string compact)
    {
        var parts = compact.Split('~');
        if (parts.Length < 2 || parts[0].Length == 0)
        {
            throw new CredentialException("invalid_credential", "not a compact SD-JWT");
        }

        var last = parts[^1];
        var disclosures = parts[1..^1];
        if (disclosures.Any(d => d.Length == 0))
        {
            throw new CredentialException("invalid_credential", "empty disclosure");
        }

        return new SdJwtParts(parts[0], disclosures, last.Length == 0 ? null : last);
    }
}

public static class SdJwt
{
    /// <summary>sha-256 over the ASCII bytes of the encoded value, base64url (RFC 9901 sections 4.2.3 and 4.3.1).</summary>
    public static string Digest(string encoded) =>
        Base64UrlEncoder.Encode(SHA256.HashData(Encoding.ASCII.GetBytes(encoded)));

    /// <summary>
    /// Issues an SD-JWT: visible claims stay in the payload, each selective claim becomes a disclosure whose
    /// digest goes into the top-level _sd array (sorted, so order reveals nothing). Returns "jwt~d1~...~dn~".
    /// </summary>
    public static string Issue(JsonObject visible, IReadOnlyDictionary<string, JsonNode?> selective, SigningCredentials signingCredentials, string type, IDictionary<string, object>? header = null)
    {
        var payload = (JsonObject)visible.DeepClone();
        var disclosures = selective.Select(c => Disclosure.Create(c.Key, c.Value)).ToList();
        if (disclosures.Count > 0)
        {
            payload["_sd"] = new JsonArray(disclosures.Select(d => d.Digest).Order(StringComparer.Ordinal).Select(d => (JsonNode)d).ToArray());
            payload["_sd_alg"] = CredentialProtocol.DigestAlgorithm;
        }

        var jwt = Sign(payload, signingCredentials, type, header);
        return jwt + "~" + string.Concat(disclosures.Select(d => d.Encoded + "~"));
    }

    internal static string Sign(JsonObject payload, SigningCredentials signingCredentials, string type, IDictionary<string, object>? header = null)
    {
        var handler = new JsonWebTokenHandler { SetDefaultTimesOnTokenCreation = false };
        var headers = new Dictionary<string, object>(header ?? new Dictionary<string, object>()) { [JwtHeaderParameterNames.Typ] = type };
        return handler.CreateToken(payload.ToJsonString(), signingCredentials, headers);
    }

    /// <summary>Resolves the disclosed claims against the payload's _sd digests; a disclosure without a digest or a repeated digest is rejected (RFC 9901 section 7.1).</summary>
    public static Dictionary<string, JsonNode?> ResolveDisclosures(JsonObject payload, IEnumerable<string> encodedDisclosures)
    {
        var digests = payload["_sd"] is JsonArray sd ? sd.Select(d => d!.GetValue<string>()).ToHashSet(StringComparer.Ordinal) : [];
        var alg = payload["_sd_alg"]?.GetValue<string>() ?? CredentialProtocol.DigestAlgorithm;
        if (alg != CredentialProtocol.DigestAlgorithm)
        {
            throw new CredentialException("invalid_credential", $"unsupported _sd_alg {alg}");
        }

        var claims = new Dictionary<string, JsonNode?>(StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var encoded in encodedDisclosures)
        {
            var disclosure = Disclosure.Parse(encoded);
            var digest = disclosure.Digest;
            if (!digests.Contains(digest) || !seen.Add(digest))
            {
                throw new CredentialException("invalid_credential", "a disclosure is not referenced by the credential or is repeated");
            }

            if (disclosure.Name is "_sd" or "..." || payload.ContainsKey(disclosure.Name) || !claims.TryAdd(disclosure.Name, disclosure.Value))
            {
                throw new CredentialException("invalid_credential", $"disclosure for '{disclosure.Name}' collides with another claim");
            }
        }

        return claims;
    }

    internal static JsonObject PayloadOf(JsonWebToken token) =>
        JsonNode.Parse(Base64UrlEncoder.Decode(token.EncodedPayload)) as JsonObject
        ?? throw new CredentialException("invalid_credential", "payload is not a JSON object");
}
