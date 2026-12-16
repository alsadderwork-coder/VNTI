using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.IdentityModel.Tokens;

namespace Vnti.Contracts.Credentials;

/// <summary>
/// Destination answers sealed to the destination node's published encryption key (ADR-037 decision 2): a compact JWE,
/// ECDH-ES on P-256 with A256GCM, whose plaintext is <c>{"product": code, "answers": {...}}</c>. The traveller's home
/// service stores and forwards it but holds no key to open it. The product code inside binds the answers to the
/// product they were given for; the node refuses them for another product.
/// </summary>
public static class SealedAnswers
{
    public const string Enc = EcdhEsJwe.A256Gcm;
    public const int MaxLength = 64 * 1024;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private sealed record Payload(string Product, Dictionary<string, string> Answers);

    /// <summary>Seals the answers for <paramref name="productCode"/> to the destination's public JWK (its kid goes into the header).</summary>
    public static string Seal(string productCode, IReadOnlyDictionary<string, string> answers, JsonObject recipientJwk)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(productCode);
        ArgumentNullException.ThrowIfNull(answers);
        var plaintext = JsonSerializer.Serialize(new Payload(productCode, answers.ToDictionary(a => a.Key, a => a.Value, StringComparer.Ordinal)), Json);
        return EcdhEsJwe.Encrypt(plaintext, recipientJwk, Enc);
    }

    /// <summary>Opens sealed answers with the node's private key; refuses another key id, another product or a malformed payload.</summary>
    public static IReadOnlyDictionary<string, string> Open(string jwe, string productCode, ECDiffieHellman key, string keyId)
    {
        if (string.IsNullOrEmpty(jwe) || jwe.Length > MaxLength)
        {
            throw new CredentialException("invalid_request", "sealed answers are missing or too large");
        }

        var decrypted = EcdhEsJwe.Decrypt(jwe, key, [Enc], keyId);
        Payload? payload;
        try
        {
            payload = JsonSerializer.Deserialize<Payload>(decrypted.Plaintext, Json);
        }
        catch (JsonException)
        {
            throw new CredentialException("invalid_request", "sealed answers are not readable");
        }

        if (payload?.Answers is null || !string.Equals(payload.Product, productCode, StringComparison.Ordinal))
        {
            throw new CredentialException("invalid_request", "sealed answers were given for another product");
        }

        return payload.Answers;
    }

    /// <summary>The key id in the JWE header, without opening it, or null when the value is not a JWE with one.</summary>
    public static string? KeyIdOf(string jwe)
    {
        var parts = (jwe ?? string.Empty).Split('.');
        if (parts.Length != 5)
        {
            return null;
        }

        try
        {
            var header = JsonNode.Parse(Base64UrlEncoder.Decode(parts[0])) as JsonObject;
            return header?["alg"]?.GetValue<string>() == EcdhEsJwe.Algorithm && header["enc"]?.GetValue<string>() == Enc ? header["kid"]?.GetValue<string>() : null;
        }
        catch (Exception e) when (e is FormatException or JsonException or ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }
}
