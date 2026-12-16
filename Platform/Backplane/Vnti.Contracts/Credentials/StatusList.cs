using System.IO.Compression;
using System.Text.Json.Nodes;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Vnti.Contracts.Credentials;

/// <summary>Status values of the Token Status List (draft-ietf-oauth-status-list section 7.1).</summary>
public enum TokenStatus : byte
{
    Valid = 0x00,
    Invalid = 0x01,
    Suspended = 0x02,
}

/// <summary>
/// The compressed status array: statuses packed least significant bit first, DEFLATE in ZLIB format
/// (RFC 1950), base64url (draft-ietf-oauth-status-list section 4).
/// </summary>
public static class StatusList
{
    public static string Encode(IReadOnlyList<byte> statuses, int bits)
    {
        RequireBits(bits);
        var perByte = 8 / bits;
        var packed = new byte[Math.Max(1, (statuses.Count + perByte - 1) / perByte)];
        for (var i = 0; i < statuses.Count; i++)
        {
            if (statuses[i] >= 1 << bits)
            {
                throw new ArgumentOutOfRangeException(nameof(statuses), $"status {statuses[i]} does not fit in {bits} bits");
            }

            packed[i / perByte] |= (byte)(statuses[i] << (i % perByte * bits));
        }

        using var output = new MemoryStream();
        using (var zlib = new ZLibStream(output, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            zlib.Write(packed);
        }

        return Base64UrlEncoder.Encode(output.ToArray());
    }

    public static byte[] Decode(string lst)
    {
        using var input = new MemoryStream(Base64UrlEncoder.DecodeBytes(lst));
        using var zlib = new ZLibStream(input, CompressionMode.Decompress);
        using var output = new MemoryStream();
        zlib.CopyTo(output);
        return output.ToArray();
    }

    public static byte Get(byte[] packed, int index, int bits)
    {
        RequireBits(bits);
        var perByte = 8 / bits;
        if (index < 0 || index / perByte >= packed.Length)
        {
            throw new CredentialException("invalid_status", $"status index {index} is outside the list");
        }

        return (byte)((packed[index / perByte] >> (index % perByte * bits)) & ((1 << bits) - 1));
    }

    private static void RequireBits(int bits)
    {
        if (bits is not (1 or 2 or 4 or 8))
        {
            throw new ArgumentOutOfRangeException(nameof(bits), "bits must be 1, 2, 4 or 8");
        }
    }
}

/// <summary>A verified Status List Token, usable offline until it expires (FR-CRE-009).</summary>
public sealed record StatusListSnapshot(string Uri, int Bits, byte[] Packed, DateTimeOffset IssuedAt, DateTimeOffset? ExpiresAt, TimeSpan? TimeToLive)
{
    public TokenStatus StatusOf(int index) => (TokenStatus)StatusList.Get(Packed, index, Bits);

    /// <summary>True once the token's exp has passed: a verifier must then fetch a fresh list or treat status as unknown.</summary>
    public bool IsExpired(DateTimeOffset now) => ExpiresAt is { } exp && now >= exp;

    /// <summary>True once ttl has passed: the verifier should refresh when online, and may keep using it offline until exp.</summary>
    public bool ShouldRefresh(DateTimeOffset now) => TimeToLive is { } ttl && now >= IssuedAt + ttl;
}

public static class StatusListToken
{
    /// <summary>Signs a Status List Token (typ statuslist+jwt, sub = its own URI, iat, exp, ttl).</summary>
    public static string Create(string uri, IReadOnlyList<byte> statuses, int bits, DateTimeOffset now, TimeSpan lifetime, TimeSpan timeToLive, SigningCredentials signingCredentials, IDictionary<string, object>? header = null)
    {
        var payload = new JsonObject
        {
            ["sub"] = uri,
            ["iat"] = now.ToUnixTimeSeconds(),
            ["exp"] = (now + lifetime).ToUnixTimeSeconds(),
            ["ttl"] = (long)timeToLive.TotalSeconds,
            ["status_list"] = new JsonObject { ["bits"] = bits, ["lst"] = StatusList.Encode(statuses, bits) },
        };
        return SdJwt.Sign(payload, signingCredentials, CredentialProtocol.StatusListType, header);
    }

    /// <summary>
    /// Verifies a Status List Token against the issuer's keys. An expired token is returned (so an offline
    /// verifier can say how stale it is) but flagged by <see cref="StatusListSnapshot.IsExpired"/>.
    /// </summary>
    public static Task<StatusListSnapshot> ReadAsync(string token, IEnumerable<SecurityKey> issuerKeys, string expectedUri) =>
        ReadAsync(token, IssuerTrust.FromKeys(issuerKeys), expectedUri, DateTimeOffset.UtcNow, null);

    /// <summary>As above, resolving the signer through <paramref name="trust"/>; with x5c the leaf must name <paramref name="issuer"/> when given.</summary>
    public static async Task<StatusListSnapshot> ReadAsync(string token, IssuerTrust trust, string expectedUri, DateTimeOffset now, string? issuer)
    {
        ArgumentNullException.ThrowIfNull(trust);
        var issuerKeys = trust.KeysFor(token, now, issuer, "invalid_status");
        var result = await new JsonWebTokenHandler().ValidateTokenAsync(token, new TokenValidationParameters
        {
            IssuerSigningKeys = issuerKeys,
            ValidTypes = [CredentialProtocol.StatusListType],
            ValidateIssuer = false,
            ValidateAudience = false,
            ValidateLifetime = false,
            RequireExpirationTime = false,
        });
        if (!result.IsValid)
        {
            throw new CredentialException("invalid_status", "the status list token signature or type is not valid");
        }

        var payload = SdJwt.PayloadOf((JsonWebToken)result.SecurityToken);
        if (payload["sub"]?.GetValue<string>() != expectedUri)
        {
            throw new CredentialException("invalid_status", "the status list token is for another URI");
        }

        var list = payload["status_list"] as JsonObject ?? throw new CredentialException("invalid_status", "status_list is missing");
        var exp = payload["exp"]?.GetValue<long>();
        var ttl = payload["ttl"]?.GetValue<long>();
        return new StatusListSnapshot(
            expectedUri,
            list["bits"]!.GetValue<int>(),
            StatusList.Decode(list["lst"]!.GetValue<string>()),
            DateTimeOffset.FromUnixTimeSeconds(payload["iat"]!.GetValue<long>()),
            exp is null ? null : DateTimeOffset.FromUnixTimeSeconds(exp.Value),
            ttl is null ? null : TimeSpan.FromSeconds(ttl.Value));
    }
}
