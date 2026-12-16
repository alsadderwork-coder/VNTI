using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.IdentityModel.Tokens;

namespace Vnti.Contracts.Credentials;

/// <summary>A decrypted JWE: its protected header and plaintext.</summary>
public sealed record DecryptedJwe(JsonObject Header, string Plaintext);

/// <summary>
/// JWE compact serialisation with ECDH-ES direct key agreement on P-256 (RFC 7516, RFC 7518 sections 4.6 and 5.3),
/// content encryption A128GCM or A256GCM: what OpenID4VP 1.0 direct_post.jwt and HAIP 1.0 section 5 use for
/// encrypted responses. The sender makes an ephemeral key per message; the key is derived with the Concat KDF.
/// </summary>
public static class EcdhEsJwe
{
    public const string Algorithm = "ECDH-ES";
    public const string A128Gcm = "A128GCM";
    public const string A256Gcm = "A256GCM";
    private const int IvBytes = 12;
    private const int TagBytes = 16;

    /// <summary>Encrypts to the recipient's public P-256 JWK; its kid, when present, goes into the header.</summary>
    public static string Encrypt(string plaintext, JsonObject recipientJwk, string enc, string? apu = null, string? apv = null)
    {
        ArgumentNullException.ThrowIfNull(recipientJwk);
        var keyBytes = KeyBytes(enc);
        using var recipient = ECDiffieHellman.Create(EcParameters(recipientJwk, includePrivate: false));
        using var ephemeral = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var ephemeralPublic = ephemeral.ExportParameters(false);
        var header = new JsonObject
        {
            ["alg"] = Algorithm,
            ["enc"] = enc,
            ["epk"] = new JsonObject
            {
                ["kty"] = "EC",
                ["crv"] = "P-256",
                ["x"] = Base64UrlEncoder.Encode(ephemeralPublic.Q.X),
                ["y"] = Base64UrlEncoder.Encode(ephemeralPublic.Q.Y),
            },
        };
        if (recipientJwk["kid"]?.GetValue<string>() is { } kid)
        {
            header["kid"] = kid;
        }

        if (apu is not null)
        {
            header["apu"] = apu;
        }

        if (apv is not null)
        {
            header["apv"] = apv;
        }

        var z = ephemeral.DeriveRawSecretAgreement(recipient.PublicKey);
        var cek = ConcatKdf(z, enc, apu, apv, keyBytes);
        var encodedHeader = Base64UrlEncoder.Encode(Encoding.UTF8.GetBytes(header.ToJsonString()));
        var iv = RandomNumberGenerator.GetBytes(IvBytes);
        var plain = Encoding.UTF8.GetBytes(plaintext);
        var cipher = new byte[plain.Length];
        var tag = new byte[TagBytes];
        using (var aes = new AesGcm(cek, TagBytes))
        {
            aes.Encrypt(iv, plain, cipher, tag, Encoding.ASCII.GetBytes(encodedHeader));
        }

        CryptographicOperations.ZeroMemory(cek);
        return $"{encodedHeader}..{Base64UrlEncoder.Encode(iv)}.{Base64UrlEncoder.Encode(cipher)}.{Base64UrlEncoder.Encode(tag)}";
    }

    /// <summary>Decrypts with the recipient's private key; refuses another algorithm, an enc outside <paramref name="allowedEnc"/>, or another kid.</summary>
    public static DecryptedJwe Decrypt(string jwe, ECDiffieHellman recipientKey, IReadOnlyCollection<string> allowedEnc, string? expectedKid = null)
    {
        ArgumentNullException.ThrowIfNull(recipientKey);
        var parts = (jwe ?? string.Empty).Split('.');
        if (parts.Length != 5 || parts[1].Length != 0)
        {
            throw new CredentialException("invalid_request", "the response is not a compact JWE with direct key agreement");
        }

        JsonObject header;
        byte[] iv, cipher, tag;
        try
        {
            header = JsonNode.Parse(Base64UrlEncoder.Decode(parts[0])) as JsonObject ?? throw new CredentialException("invalid_request", "the JWE header is not an object");
            iv = Base64UrlEncoder.DecodeBytes(parts[2]);
            cipher = Base64UrlEncoder.DecodeBytes(parts[3]);
            tag = Base64UrlEncoder.DecodeBytes(parts[4]);
        }
        catch (Exception e) when (e is FormatException or System.Text.Json.JsonException or ArgumentException)
        {
            throw new CredentialException("invalid_request", "the JWE is malformed");
        }

        var enc = header["enc"]?.GetValue<string>();
        if (header["alg"]?.GetValue<string>() != Algorithm || enc is null || !allowedEnc.Contains(enc) || header["zip"] is not null)
        {
            throw new CredentialException("invalid_request", "the JWE algorithm or content encryption is not accepted");
        }

        if (expectedKid is not null && header["kid"]?.GetValue<string>() != expectedKid)
        {
            throw new CredentialException("invalid_request", "the JWE is for another key");
        }

        if (iv.Length != IvBytes || tag.Length != TagBytes || header["epk"] is not JsonObject epk)
        {
            throw new CredentialException("invalid_request", "the JWE is malformed");
        }

        ECDiffieHellman sender;
        try
        {
            sender = ECDiffieHellman.Create(EcParameters(epk, includePrivate: false));
        }
        catch (CryptographicException)
        {
            throw new CredentialException("invalid_request", "the ephemeral key is not a valid P-256 point");
        }

        using (sender)
        {
            var z = recipientKey.DeriveRawSecretAgreement(sender.PublicKey);
            var cek = ConcatKdf(z, enc, header["apu"]?.GetValue<string>(), header["apv"]?.GetValue<string>(), KeyBytes(enc));
            var plain = new byte[cipher.Length];
            try
            {
                using var aes = new AesGcm(cek, TagBytes);
                aes.Decrypt(iv, cipher, tag, plain, Encoding.ASCII.GetBytes(parts[0]));
            }
            catch (AuthenticationTagMismatchException)
            {
                throw new CredentialException("invalid_request", "the JWE does not decrypt");
            }
            finally
            {
                CryptographicOperations.ZeroMemory(cek);
            }

            return new DecryptedJwe(header, Encoding.UTF8.GetString(plain));
        }
    }

    /// <summary>The public JWK of an encryption key, with its kid and alg (OpenID4VP 1.0 section 8.3: each key carries alg).</summary>
    public static JsonObject PublicJwk(ECDiffieHellman key, string kid)
    {
        var p = key.ExportParameters(false);
        return new JsonObject
        {
            ["kty"] = "EC",
            ["crv"] = "P-256",
            ["x"] = Base64UrlEncoder.Encode(p.Q.X),
            ["y"] = Base64UrlEncoder.Encode(p.Q.Y),
            ["use"] = "enc",
            ["alg"] = Algorithm,
            ["kid"] = kid,
        };
    }

    /// <summary>Reads a P-256 JWK (public, or private with d) for key agreement.</summary>
    public static ECParameters EcParameters(JsonObject jwk, bool includePrivate)
    {
        if (jwk["kty"]?.GetValue<string>() != "EC" || jwk["crv"]?.GetValue<string>() != "P-256")
        {
            throw new CredentialException("invalid_request", "only P-256 EC keys are supported");
        }

        var parameters = new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            Q = new ECPoint
            {
                X = Base64UrlEncoder.DecodeBytes(jwk["x"]!.GetValue<string>()),
                Y = Base64UrlEncoder.DecodeBytes(jwk["y"]!.GetValue<string>()),
            },
        };
        if (includePrivate)
        {
            parameters.D = Base64UrlEncoder.DecodeBytes(jwk["d"]?.GetValue<string>() ?? throw new CredentialException("invalid_request", "the key has no private part"));
        }

        parameters.Validate();
        return parameters;
    }

    private static int KeyBytes(string enc) => enc switch
    {
        A128Gcm => 16,
        A256Gcm => 32,
        _ => throw new CredentialException("invalid_request", $"unsupported enc {enc}"),
    };

    /// <summary>Concat KDF (NIST SP 800-56A, RFC 7518 section 4.6.2) with SHA-256; AlgorithmID is enc for direct key agreement.</summary>
    private static byte[] ConcatKdf(byte[] z, string enc, string? apu, string? apv, int keyBytes)
    {
        using var buffer = new MemoryStream();
        var four = new byte[4];
        void Int(int value)
        {
            BinaryPrimitives.WriteInt32BigEndian(four, value);
            buffer.Write(four);
        }

        void Field(byte[] data)
        {
            Int(data.Length);
            buffer.Write(data);
        }

        Int(1);
        buffer.Write(z);
        Field(Encoding.ASCII.GetBytes(enc));
        Field(apu is null ? [] : Base64UrlEncoder.DecodeBytes(apu));
        Field(apv is null ? [] : Base64UrlEncoder.DecodeBytes(apv));
        Int(keyBytes * 8);
        var digest = SHA256.HashData(buffer.ToArray());
        CryptographicOperations.ZeroMemory(z);
        return digest[..keyBytes];
    }
}
