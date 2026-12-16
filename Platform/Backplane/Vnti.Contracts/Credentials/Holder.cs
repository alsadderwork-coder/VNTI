using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Vnti.Contracts.Credentials;

/// <summary>
/// The wallet side: key proofs for OpenID4VCI 1.0 and presentations with selective disclosure and Key
/// Binding (RFC 9901). The holder key stays with the caller (in a mobile wallet: the platform keystore).
/// </summary>
public static class Holder
{
    /// <summary>
    /// OpenID4VCI 1.0 jwt key proof: typ openid4vci-proof+jwt, the public key in the jwk header, aud = credential issuer,
    /// the issuer's c_nonce, and the wallet provider's key attestation in the key_attestation header when there is one (Appendix D.1).
    /// </summary>
    public static string CreateProof(ECDsa holderKey, string credentialIssuer, string cNonce, DateTimeOffset now, string? keyAttestation = null)
    {
        var payload = new JsonObject
        {
            ["aud"] = credentialIssuer,
            ["iat"] = now.ToUnixTimeSeconds(),
            ["nonce"] = cNonce,
        };
        var jwk = EcJwk.PublicJwk(holderKey).ToDictionary(p => p.Key, p => (object)p.Value!.GetValue<string>());
        var header = new Dictionary<string, object> { ["jwk"] = jwk };
        if (keyAttestation is not null)
        {
            header[KeyAttestation.ProofHeader] = keyAttestation;
        }

        return SdJwt.Sign(payload, HolderCredentials(holderKey), CredentialProtocol.ProofType, header);
    }

    /// <summary>
    /// Builds a presentation that reveals only the named claims, with a KB-JWT bound to the verifier's
    /// audience and nonce. The caller restricts names to the verifier's registered claim set (FR-CRE-011).
    /// </summary>
    public static string Present(string sdJwt, IReadOnlyCollection<string> disclose, ECDsa holderKey, string audience, string nonce, DateTimeOffset now)
    {
        var parts = SdJwtParts.Parse(sdJwt);
        var selected = parts.Disclosures.Where(d => disclose.Contains(Disclosure.Parse(d).Name)).ToList();
        var presented = new SdJwtParts(parts.IssuerJwt, selected, null);
        var payload = new JsonObject
        {
            ["iat"] = now.ToUnixTimeSeconds(),
            ["aud"] = audience,
            ["nonce"] = nonce,
            ["sd_hash"] = SdJwt.Digest(presented.WithoutKeyBinding),
        };
        var kb = SdJwt.Sign(payload, HolderCredentials(holderKey), CredentialProtocol.KeyBindingType);
        return presented.WithoutKeyBinding + kb;
    }

    /// <summary>The claim names a credential lets the holder disclose.</summary>
    public static IReadOnlyList<string> DisclosableClaims(string sdJwt) =>
        SdJwtParts.Parse(sdJwt).Disclosures.Select(d => Disclosure.Parse(d).Name).ToList();

    /// <summary>
    /// Signing credentials for a holder key without the provider cache: IdentityModel caches signature providers by
    /// key thumbprint, and a wallet reloads the same key from its keystore as a new object, so a cached provider
    /// would still hold the previous, disposed instance.
    /// </summary>
    internal static SigningCredentials HolderCredentials(ECDsa holderKey) =>
        new(new ECDsaSecurityKey(holderKey), SecurityAlgorithms.EcdsaSha256) { CryptoProviderFactory = new CryptoProviderFactory { CacheSignatureProviders = false } };
}
