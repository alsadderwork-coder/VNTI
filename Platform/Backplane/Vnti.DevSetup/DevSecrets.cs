using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.IdentityModel.Tokens;
using Vnti.Credentials;
using Vnti.Federation;

namespace Vnti.DevSetup;

/// <summary>Development credentials of one synthetic verifier (carrier or border authority).</summary>
public sealed record DevVerifier(string Country, string ClientId, string Name, string ClaimSet, string PrivateKeyPath, string PublicJwkPath);

public sealed record DevNode(string Country, string TokenKeyPath, string FederationKeyPath, string CredentialKeyPath, string CredentialEcKeyPath, string CredentialChainPath, string FieldKeyId, string FieldKey, string LookupKey, string WebhookSecret, string SupervisorPassword, string OfficerPassword);

public sealed record DevHub(string TokenKeyPath, string FederationKeyPath, string FieldKeyId, string FieldKey, string LookupKey, string ReviewerPassword);

public sealed record DevSecretSet(string Directory, string TrustBundlePath, DevHub Hub, IReadOnlyList<DevNode> Nodes, IReadOnlyList<DevVerifier> Verifiers);

/// <summary>
/// Generates the local stack's development secrets (CLAUDE.md section 4: synthetic, never production).
/// Each country gets its own root key, which signs its node's trust entry; the operator root signs
/// only the hub entry (ADR-002). Every deployment gets its own token, federation and (nodes)
/// credential keys, field encryption keys and webhook secret. Root private keys stay in this folder.
/// </summary>
public static class DevSecrets
{
    private const int KeyBits = 3072;

    /// <summary>The node base URL the local compose stack uses; it is the credential issuer named in the node certificate.</summary>
    public static string ComposeNodeBaseUrl(string country) => $"http://node-{country.ToLowerInvariant()}:8080";

    public static DevSecretSet Generate(string directory, IReadOnlyList<string> countries, TimeSpan? trustLifetime = null, Func<string, string>? nodeBaseUrl = null)
    {
        nodeBaseUrl ??= ComposeNodeBaseUrl;
        Directory.CreateDirectory(directory);
        var now = DateTimeOffset.UtcNow;
        var notAfter = now + (trustLifetime ?? TimeSpan.FromDays(365));
        var roots = new List<TrustBundle.Root>();
        var certificateRoots = new List<TrustBundle.CertificateRoot>();
        var entries = new List<string>();

        string WriteKey(string name, out RSA rsa)
        {
            rsa = RSA.Create(KeyBits);
            var path = Path.Combine(directory, name);
            File.WriteAllText(path, rsa.ExportPkcs8PrivateKeyPem());
            return path;
        }

        JsonWebKey PublicJwk(RSA rsa)
        {
            var jwk = JsonWebKeyConverter.ConvertFromRSASecurityKey(new RsaSecurityKey(rsa.ExportParameters(false)));
            jwk.Kid = Base64UrlEncoder.Encode(jwk.ComputeJwkThumbprint());
            jwk.Alg = SecurityAlgorithms.RsaSha256;
            return jwk;
        }

        JsonElement RootElement(JsonWebKey jwk) => JsonSerializer.SerializeToElement(new { kty = jwk.Kty, n = jwk.N, e = jwk.E, kid = jwk.Kid, alg = jwk.Alg, use = "sig" });

        SigningCredentials Credentials(RSA rsa, JsonWebKey jwk) => new(new RsaSecurityKey(rsa) { KeyId = jwk.Kid }, SecurityAlgorithms.RsaSha256);

        // Operator root and hub.
        WriteKey("operator-root.pem", out var operatorRoot);
        var operatorJwk = PublicJwk(operatorRoot);
        roots.Add(new TrustBundle.Root(FederationProtocol.OperatorAuthority, [RootElement(operatorJwk)]));
        var hubToken = WriteKey("hub-token.pem", out _);
        var hubFederation = WriteKey("hub-federation.pem", out var hubFederationKey);
        entries.Add(TrustEntryIssuer.Sign(FederationProtocol.OperatorAuthority, FederationProtocol.HubDeploymentId, null, [PublicJwk(hubFederationKey)], now.AddMinutes(-5), notAfter, Credentials(operatorRoot, operatorJwk)));
        var hub = new DevHub(hubToken, hubFederation, "dev1", Secret(32), Secret(32), Password());

        var nodes = new List<DevNode>();
        var verifiers = new List<DevVerifier>();
        foreach (var country in countries.Select(c => c.ToUpperInvariant()))
        {
            var lower = country.ToLowerInvariant();
            WriteKey($"{country}-root.pem", out var countryRoot);
            var countryJwk = PublicJwk(countryRoot);
            roots.Add(new TrustBundle.Root(country, [RootElement(countryJwk)]));
            var token = WriteKey($"node-{lower}-token.pem", out _);
            var federation = WriteKey($"node-{lower}-federation.pem", out var federationKey);
            var credential = WriteKey($"node-{lower}-credential.pem", out _);

            // ADR-027: the country credential CA (EC P-256, the trust anchor) issues the node's ES256 credential certificate.
            using var caKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            File.WriteAllText(Path.Combine(directory, $"{country}-credential-ca.pem"), caKey.ExportPkcs8PrivateKeyPem());
            var ca = CertificateFactory.CreateRoot(caKey, $"VNTI {country} credential CA (development)", now.AddMinutes(-5), now.AddYears(5));
            File.WriteAllText(Path.Combine(directory, $"{country}-credential-ca.crt"), ca.ExportCertificatePem());
            certificateRoots.Add(new TrustBundle.CertificateRoot(country, CertificatePurposes.Credential, [Convert.ToBase64String(ca.RawData)]));
            using var issuerKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            var credentialEc = Path.Combine(directory, $"node-{lower}-credential-ec.pem");
            File.WriteAllText(credentialEc, issuerKey.ExportPkcs8PrivateKeyPem());
            var leaf = CertificateFactory.CreateLeaf(ca, caKey, issuerKey, $"VNTI {country} credential issuer (development)", nodeBaseUrl(country), now.AddMinutes(-5), notAfter);
            var credentialChain = Path.Combine(directory, $"node-{lower}-credential-chain.pem");
            File.WriteAllText(credentialChain, leaf.ExportCertificatePem());
            entries.Add(TrustEntryIssuer.Sign(country, FederationProtocol.NodeDeploymentId(country), country, [PublicJwk(federationKey)], now.AddMinutes(-5), notAfter, Credentials(countryRoot, countryJwk)));
            nodes.Add(new DevNode(country, token, federation, credential, credentialEc, credentialChain, "dev1", Secret(32), Secret(32), Secret(32), Password(), Password()));

            foreach (var (claimSet, name) in new[] { ("carrier", "Synthetic Air"), ("border", $"Border authority {country}") })
            {
                var clientId = $"{claimSet}-{lower}";
                var privatePath = WriteKey($"verifier-{clientId}.pem", out var verifierKey);
                var publicPath = Path.Combine(directory, $"verifier-{clientId}.jwk.json");
                File.WriteAllText(publicPath, RootElement(PublicJwk(verifierKey)).GetRawText());
                verifiers.Add(new DevVerifier(country, clientId, name, claimSet, privatePath, publicPath));
            }
        }

        var bundlePath = Path.Combine(directory, "trust-bundle.json");
        File.WriteAllText(bundlePath, new TrustBundle(roots, entries, null, certificateRoots).ToJson());
        return new DevSecretSet(directory, bundlePath, hub, nodes, verifiers);
    }

    public static string Secret(int bytes) => Convert.ToBase64String(RandomNumberGenerator.GetBytes(bytes));

    /// <summary>A random 20-character password (above the 15-character policy).</summary>
    public static string Password() => RandomNumberGenerator.GetString("abcdefghijkmnpqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ23456789", 20);
}
