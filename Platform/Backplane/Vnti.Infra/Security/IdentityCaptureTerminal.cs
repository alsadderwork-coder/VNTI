using System.Globalization;
using System.Security.Cryptography;
using System.Text;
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
/// </summary>
public sealed class IdentityCaptureTerminal(FieldProtector protector, IdentityCaptureOptions options, TimeProvider timeProvider)
{
    /// <summary>Time to take the selfie, read the chip and send both.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(15);

    private const string TagPrefix = "vnti1-";
    private const int NonceHex = 24;
    private const int ExpiryHex = 10;
    private const int MacHex = 64;

    public IdentityCaptureView Start(Guid accountId)
    {
        if (!options.Enabled)
        {
            throw ServiceProblemException.Conflict("kyc-not-configured", "this country has not connected its identity provider yet, so the app cannot verify your identity");
        }

        var expires = DateTimeOffset.FromUnixTimeSeconds(timeProvider.GetUtcNow().Add(Lifetime).ToUnixTimeSeconds());
        var nonce = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(NonceHex / 2));
        var expiry = expires.ToUnixTimeSeconds().ToString("x10", CultureInfo.InvariantCulture);
        return new(FaceCaptureToken.RegulaProvider, options.ServiceUrl!.TrimEnd('/'), $"{TagPrefix}{nonce}-{expiry}-{Mac(accountId, nonce, expiry)}", expires);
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
        var parts = tag.StartsWith(TagPrefix, StringComparison.Ordinal) ? tag[TagPrefix.Length..].Split('-') : [];
        if (parts is not [{ Length: NonceHex } nonce, { Length: ExpiryHex } expiry, { Length: MacHex } mac]
            || !CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(mac), Encoding.ASCII.GetBytes(Mac(accountId, nonce, expiry)))
            || !long.TryParse(expiry, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var seconds))
        {
            return false;
        }

        expires = DateTimeOffset.FromUnixTimeSeconds(seconds);
        return true;
    }

    private string Mac(Guid accountId, string nonce, string expiry) => protector.Lookup($"identity-capture-tag|{accountId:N}|{nonce}|{expiry}");
}
