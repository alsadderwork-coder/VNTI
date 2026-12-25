using System.Buffers.Binary;
using System.Buffers.Text;
using System.Security.Cryptography;
using Vnti.Core.Services;
using Vnti.Core.Services.Providers;
using Vnti.Infra.Settings;

namespace Vnti.Infra.Security;

/// <summary>What the app needs to run the provider's SDK for one capture.</summary>
public sealed record IdentityCaptureView(string Provider, string ServiceUrl, string Tag, DateTimeOffset ExpiresAt);

/// <summary>
/// ADR-075: issues the one-time tag a real face capture is bound to and checks it when the capture comes back. The tag
/// is a keyed MAC over the account and an expiry, so a capture made by or for someone else, or an old one, is refused
/// before the provider is asked. The provider returns the tag with its verdict, and the Business host compares it.
/// The tag has the 36 characters the Face API can store: base64url over the expiry, a nonce and 128 bits of the MAC.
/// </summary>
public sealed class IdentityCaptureTerminal(FieldProtector protector, IdentityCaptureOptions options, TimeProvider timeProvider)
{
    /// <summary>Time to take the selfie, read the chip and send both.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(15);

    private const int ExpiryBytes = 5;
    private const int NonceBytes = 6;
    private const int MacBytes = 16;
    private const int TagBytes = ExpiryBytes + NonceBytes + MacBytes;

    public IdentityCaptureView Start(Guid accountId)
    {
        if (!options.Enabled)
        {
            throw ServiceProblemException.Conflict("kyc-not-configured", "this country has not connected its identity provider yet, so the app cannot verify your identity");
        }

        var expires = DateTimeOffset.FromUnixTimeSeconds(timeProvider.GetUtcNow().Add(Lifetime).ToUnixTimeSeconds());
        Span<byte> tag = stackalloc byte[TagBytes];
        Span<byte> seconds = stackalloc byte[sizeof(long)];
        BinaryPrimitives.WriteInt64BigEndian(seconds, expires.ToUnixTimeSeconds());
        seconds[^ExpiryBytes..].CopyTo(tag);
        RandomNumberGenerator.Fill(tag.Slice(ExpiryBytes, NonceBytes));
        Mac(accountId, tag[..^MacBytes]).CopyTo(tag[^MacBytes..]);
        return new(FaceCaptureToken.RegulaProvider, options.ServiceUrl!.TrimEnd('/'), Base64Url.EncodeToString(tag), expires);
    }

    /// <summary>The real capture behind a face token, or null when the token is a simulated one this deployment accepts.</summary>
    public FaceCaptureToken? Check(Guid accountId, string faceToken)
    {
        if (!FaceCaptureToken.IsCapture(faceToken))
        {
            return options.AcceptsSimulated
                ? null
                : throw ServiceProblemException.Invalid("face", "verify your identity in the VNTI app: this country accepts live captures only");
        }

        if (!options.Enabled)
        {
            throw ServiceProblemException.Conflict("kyc-not-configured", "this country has not connected its identity provider yet");
        }

        if (!FaceCaptureToken.TryParse(faceToken, out var capture) || !IssuedTo(accountId, capture.Tag, out var expires))
        {
            throw ServiceProblemException.Invalid("face", "the face capture was not made for this account: take the selfie again");
        }

        return expires >= timeProvider.GetUtcNow() ? capture : throw ServiceProblemException.Invalid("face", "the face capture has expired: take the selfie again");
    }

    private bool IssuedTo(Guid accountId, string tag, out DateTimeOffset expires)
    {
        expires = default;
        Span<byte> bytes = stackalloc byte[TagBytes];
        if (tag.Length != Base64Url.GetEncodedLength(TagBytes)
            || !Base64Url.TryDecodeFromChars(tag, bytes, out var written) || written != TagBytes
            || !CryptographicOperations.FixedTimeEquals(bytes[^MacBytes..], Mac(accountId, bytes[..^MacBytes])))
        {
            return false;
        }

        Span<byte> seconds = stackalloc byte[sizeof(long)];
        seconds.Clear();
        bytes[..ExpiryBytes].CopyTo(seconds[^ExpiryBytes..]);
        expires = DateTimeOffset.FromUnixTimeSeconds(BinaryPrimitives.ReadInt64BigEndian(seconds));
        return true;
    }

    private byte[] Mac(Guid accountId, ReadOnlySpan<byte> issued) =>
        Convert.FromHexString(protector.Lookup($"identity-capture-tag|{accountId:N}|{Convert.ToHexStringLower(issued)}"))[..MacBytes];
}
