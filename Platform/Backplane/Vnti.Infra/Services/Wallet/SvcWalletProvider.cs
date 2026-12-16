using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Vnti.Contracts.Credentials;
using Vnti.Core.Services;
using Vnti.Infra.Integration;
using Vnti.Infra.Security;
using Vnti.Infra.Security.Tokens;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Attachments;
using Vnti.Infra.Services.Cards;
using Vnti.Infra.Services.Catalogue;
using Vnti.Infra.Services.Exchange;
using Vnti.Infra.Services.Financial;
using Vnti.Infra.Services.Identity;
using Vnti.Infra.Services.Notifications;
using Vnti.Infra.Services.Travellers;
using Vnti.Infra.Services.Trips;
using Vnti.Infra.Services.Trust;
using Vnti.Infra.Settings;

namespace Vnti.Infra.Services.Wallet;

/// <summary>Wallet provider settings of the home service (section "WalletProvider", ADR-027 decision 7).</summary>
public sealed class WalletProviderOptions
{
    public const string Section = "WalletProvider";

    /// <summary>The issuer identifier in attestations: the home service's public URL.</summary>
    public string Issuer { get; set; } = "https://home.vnti.example";

    /// <summary>The client id every instance of the VNTI Android wallet shares (HAIP 1.0 section 4.4.1).</summary>
    public string ClientId { get; set; } = "vnti-wallet-android";

    public string WalletName { get; set; } = "VNTI Wallet";

    public string? WalletLink { get; set; }

    /// <summary>ES256 key and certificate chain issued by the operator's wallet provider CA.</summary>
    public string? SigningKeyPemPath { get; set; }

    public string? CertificateChainPemPath { get; set; }

    /// <summary>PEM file of the pinned Android attestation roots (Google's in production, a test root in the pilot).</summary>
    public string? AndroidRootsPemPath { get; set; }

    /// <summary>Android attestation status list (revocations); unset turns the check off (pilot only).</summary>
    public string? RevocationListUrl { get; set; }

    public List<string> PackageNames { get; set; } = ["tech.dalil.vnti.wallet"];

    /// <summary>Lower-case hex SHA-256 digests of the release signing certificates; empty accepts any signer (pilot only).</summary>
    public List<string> SigningCertificateDigests { get; set; } = [];

    public bool RequireVerifiedBoot { get; set; } = true;

    /// <summary>Accept keys without hardware attestation, proven by a signature over the challenge (pilot, CI and emulators only).</summary>
    public bool AllowSoftwareKeys { get; set; }

    public int AttestationLifetimeHours { get; set; } = 24;
}

/// <summary>The home service's wallet provider signing certificate, kept apart from node credential certificates.</summary>
public sealed record WalletProviderCertificate(IssuerCertificate Certificate);

/// <summary>Revocation status of Android attestation certificates, by serial in lower-case hex.</summary>
public interface IAndroidRevocationList
{
    Task<Func<string, bool>?> GetAsync(CancellationToken cancellationToken);
}

/// <summary>Evidence for one key: an Android attestation chain, or (software keys only) a public JWK and a signature over the challenge.</summary>
public sealed record WalletKeyEvidence(
    [property: JsonPropertyName("certificateChain")] IReadOnlyList<string>? CertificateChain,
    [property: JsonPropertyName("jwk")] JsonObject? Jwk,
    [property: JsonPropertyName("proof")] string? Proof);

public sealed record WalletAttestationRequest(
    [property: JsonPropertyName("challenge")] string Challenge,
    [property: JsonPropertyName("instanceKey")] WalletKeyEvidence InstanceKey,
    [property: JsonPropertyName("holderKeys")] IReadOnlyList<WalletKeyEvidence>? HolderKeys);

public sealed record WalletAttestationResult(
    [property: JsonPropertyName("clientId")] string ClientId,
    [property: JsonPropertyName("clientAttestation")] string ClientAttestation,
    [property: JsonPropertyName("keyAttestation")] string? KeyAttestation,
    [property: JsonPropertyName("keyStorage")] string KeyStorage,
    [property: JsonPropertyName("expiresAt")] DateTimeOffset ExpiresAt);

/// <summary>
/// The home service as wallet provider for the VNTI Android app (ADR-027 decision 7). It checks Android key attestation
/// for the wallet instance key and the holder keys against a fresh challenge, then issues a client attestation
/// (OpenID4VCI 1.0 Appendix E) and a key attestation (Appendix D) signed with its certificate in x5c. Nodes trust
/// the operator's wallet provider CA from the trust bundle. It holds no traveller data.
/// </summary>
public sealed class SvcWalletProvider(WalletProviderOptions options, WalletProviderCertificate certificate, FieldProtector protector, IAndroidRevocationList revocations, TimeProvider timeProvider)
{
    public static readonly TimeSpan ChallengeLifetime = TimeSpan.FromMinutes(5);
    private static readonly Lazy<IReadOnlyList<X509Certificate2>> NoRoots = new(() => []);
    private IReadOnlyList<X509Certificate2>? _roots;

    /// <summary>A challenge for the device to put into its attestations: issue time and a keyed MAC, valid on every replica.</summary>
    public string Challenge()
    {
        var seconds = timeProvider.GetUtcNow().ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        return seconds + "." + Mac(seconds);
    }

    public async Task<WalletAttestationResult> AttestAsync(WalletAttestationRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var now = timeProvider.GetUtcNow();
        if (!ChallengeIsCurrent(request.Challenge, now))
        {
            throw ServiceProblemException.Invalid("challenge", "the challenge is unknown or expired; ask for a new one");
        }

        if (request.HolderKeys is { Count: > 10 })
        {
            throw ServiceProblemException.Invalid("holderKeys", "at most 10 holder keys per request");
        }

        var revoked = await revocations.GetAsync(cancellationToken);
        var instance = await VerifyKeyAsync(request.InstanceKey, request.Challenge, now, revoked);
        var holders = new List<(JsonObject Jwk, string Storage)>();
        foreach (var evidence in request.HolderKeys ?? [])
        {
            holders.Add(await VerifyKeyAsync(evidence, request.Challenge, now, revoked));
        }

        var lifetime = TimeSpan.FromHours(options.AttestationLifetimeHours);
        var cert = certificate.Certificate;
        var clientAttestation = ClientAttestation.Create(options.Issuer, options.ClientId, instance.Jwk, options.WalletName, options.WalletLink, instance.Storage, now, lifetime, cert.Credentials, cert.Chain);
        string? keyAttestation = null;
        if (holders.Count > 0)
        {
            var weakest = holders.Select(h => h.Storage).OrderBy(KeyAttestation.Rank).First();
            keyAttestation = KeyAttestation.Create(options.Issuer, holders.Select(h => h.Jwk), weakest, [], now, lifetime, null, cert.Credentials, cert.Chain);
        }

        return new WalletAttestationResult(options.ClientId, clientAttestation, keyAttestation, instance.Storage, now + lifetime);
    }

    private async Task<(JsonObject Jwk, string Storage)> VerifyKeyAsync(WalletKeyEvidence? evidence, string challenge, DateTimeOffset now, Func<string, bool>? revoked)
    {
        if (evidence?.CertificateChain is { Count: > 0 } chainText)
        {
            List<X509Certificate2> chain;
            try
            {
                chain = chainText.Select(c => X509CertificateLoader.LoadCertificate(Convert.FromBase64String(c))).ToList();
            }
            catch (Exception e) when (e is FormatException or CryptographicException)
            {
                throw ServiceProblemException.Invalid("certificateChain", "a certificate is not base64 DER");
            }

            try
            {
                var key = AndroidKeyAttestation.Verify(chain, Roots(), Encoding.UTF8.GetBytes(challenge), new AndroidAttestationPolicy(options.PackageNames, options.SigningCertificateDigests, options.RequireVerifiedBoot), revoked);
                return (key.PublicJwk, key.KeyStorage);
            }
            catch (CredentialException e)
            {
                throw ServiceProblemException.Invalid("certificateChain", e.Message);
            }
        }

        if (evidence?.Jwk is { } jwk && options.AllowSoftwareKeys)
        {
            try
            {
                return (await KeyPossessionProof.VerifyAsync(jwk, evidence.Proof, challenge, now, ChallengeLifetime), KeyAttestation.Software);
            }
            catch (CredentialException e)
            {
                throw ServiceProblemException.Invalid("proof", e.Message);
            }
        }

        throw ServiceProblemException.Invalid("key", options.AllowSoftwareKeys ? "an Android attestation chain or a software key with its proof is required" : "an Android key attestation chain is required");
    }

    private IReadOnlyList<X509Certificate2> Roots()
    {
        if (_roots is null)
        {
            _roots = string.IsNullOrWhiteSpace(options.AndroidRootsPemPath) ? NoRoots.Value : X509Trust.ReadPem(File.ReadAllText(options.AndroidRootsPemPath));
        }

        return _roots.Count > 0 ? _roots : throw ServiceProblemException.Invalid("certificateChain", "no Android attestation roots are configured");
    }

    private bool ChallengeIsCurrent(string? challenge, DateTimeOffset now)
    {
        var dot = challenge?.IndexOf('.', StringComparison.Ordinal) ?? -1;
        if (dot <= 0 || !long.TryParse(challenge.AsSpan(0, dot), NumberStyles.None, CultureInfo.InvariantCulture, out var seconds))
        {
            return false;
        }

        var age = now - DateTimeOffset.FromUnixTimeSeconds(seconds);
        return age >= TimeSpan.FromSeconds(-30) && age <= ChallengeLifetime
            && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(challenge![(dot + 1)..]), Encoding.ASCII.GetBytes(Mac(challenge[..dot])));
    }

    private string Mac(string seconds) => protector.Lookup("WALLETCHALLENGE" + seconds)[..32];
}

/// <summary>
/// Google's Android attestation status list (https://android.googleapis.com/attestation/status), fetched over
/// HTTP and cached for an hour. A fetch failure keeps the last list; with none yet, attestation is refused.
/// </summary>
public sealed class HttpAndroidRevocationList(HttpClient http, WalletProviderOptions options, TimeProvider timeProvider) : IAndroidRevocationList, IDisposable
{
    private static readonly TimeSpan CacheFor = TimeSpan.FromHours(1);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private HashSet<string>? _revoked;
    private DateTimeOffset _fetchedAt;

    public void Dispose() => _gate.Dispose();

    public async Task<Func<string, bool>?> GetAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(options.RevocationListUrl))
        {
            return null;
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_revoked is null || timeProvider.GetUtcNow() - _fetchedAt > CacheFor)
            {
                try
                {
                    using var document = JsonDocument.Parse(await http.GetStringAsync(options.RevocationListUrl, cancellationToken));
                    _revoked = document.RootElement.GetProperty("entries").EnumerateObject().Select(e => e.Name.ToLowerInvariant().TrimStart('0')).ToHashSet(StringComparer.Ordinal);
                    _fetchedAt = timeProvider.GetUtcNow();
                }
                catch (Exception e) when (e is HttpRequestException or JsonException or KeyNotFoundException or TaskCanceledException)
                {
                    if (_revoked is null)
                    {
                        throw ServiceProblemException.Conflict("revocation-unavailable", "the attestation revocation list is not available; try again later");
                    }
                }
            }

            var revoked = _revoked;
            return serial => revoked.Contains(serial);
        }
        finally
        {
            _gate.Release();
        }
    }
}
