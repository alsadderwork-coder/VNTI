using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.IdentityModel.Tokens;
using Vnti.Core.Services.Payments;
using Vnti.Contracts.Credentials;
using Vnti.Contracts.Federation;

namespace Vnti.Admin.DevSetup;

/// <summary>Development credentials of one synthetic verifier (carrier or border authority).</summary>
public sealed record DevVerifier(string Country, string ClientId, string Name, string ClaimSet, string PrivateKeyPath, string PublicJwkPath);

public sealed record DevNode(string Country, string TokenKeyPath, string FederationKeyPath, string CredentialKeyPath, string CredentialEcKeyPath, string CredentialChainPath, string FieldKeyId, string FieldKey, string LookupKey, string WebhookSecret, string SupervisorPassword, string OfficerPassword, string AnswerKeyPath = "", string BusinessApiKey = "", string CountryGrantsPath = "");

/// <summary>One country's traveller home service (ADR-031): its own keys, vault keys, staff password and wallet provider certificate.</summary>
public sealed record DevHome(string Country, string TokenKeyPath, string FederationKeyPath, string FieldKeyId, string FieldKey, string LookupKey, string ReviewerPassword, string WalletProviderKeyPath, string WalletProviderChainPath);

/// <summary>Android key attestation roots the home services accept: Google's and a development root for simulated devices in tests.</summary>
public sealed record DevAndroidRoots(string RootsPath, string TestRootKeyPath, string TestRootPath);

/// <param name="PlatformFees">Per country, the operator-signed platform fee schedule file (ADR-032 A4); a country without one is charged no platform fee.</param>
public sealed record DevSecretSet(string Directory, string TrustBundlePath, IReadOnlyList<DevHome> Homes, IReadOnlyList<DevNode> Nodes, IReadOnlyList<DevVerifier> Verifiers, DevAndroidRoots Android, IReadOnlyDictionary<string, string> PlatformFees)
{
    public DevHome Home(string country) => Homes.Single(h => string.Equals(h.Country, country, StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// Generates the local stack's development secrets (CLAUDE.md section 4: synthetic, never production).
/// Each country gets its own root key, which signs the directory entries of its National Node and its traveller
/// home service (ADR-002, ADR-031: no central hub). The operator keeps the wallet provider CA of the mobile app and a root
/// that signs only its platform fee schedules (ADR-032), never a deployment entry.
/// Every deployment gets its own token, federation and (nodes) credential keys, field encryption keys and
/// webhook secret. Root private keys stay in this folder.
/// </summary>
public static class DevSecrets
{
    private const int KeyBits = 3072;

    /// <summary>The node base URL the local compose stack uses; it is the credential issuer named in the node certificate.</summary>
    public static string ComposeNodeBaseUrl(string country) => $"http://node-{country.ToLowerInvariant()}:8080";

    /// <summary>
    /// ADR-044: the compose service of a deployment's integration host (federation, machine endpoints, outbox relay).
    /// Only other deployments and the simulators call it; no browser or phone does.
    /// </summary>
    public static string ComposeIntegrationUrl(string deployment, string country) => $"http://{deployment}-{country.ToLowerInvariant()}-integration:8080";

    /// <summary>ADR-044: the compose service of a country's Business host (gRPC, cleartext HTTP/2 inside the compose network).</summary>
    public static string ComposeBusinessUrl(string country) => $"http://business-{country.ToLowerInvariant()}:8080";

    /// <summary>A home service's URL in the local compose stack: its wallet provider issuer and certificate subject URI.</summary>
    public static string ComposeHomeBaseUrl(string country) => $"http://home-{country.ToLowerInvariant()}:8080";

    /// <summary>Synthetic operator platform fees of the local stack (ADR-032 A4): see <see cref="DemoCountries.PlatformFees"/>.</summary>
    public static IReadOnlyDictionary<string, PlatformFee> PilotPlatformFees => DemoCountries.PlatformFees;

    public static DevSecretSet Generate(string directory, IReadOnlyList<string> countries, TimeSpan? trustLifetime = null, Func<string, string>? nodeBaseUrl = null, Func<string, string>? homeBaseUrl = null, IReadOnlyDictionary<string, PlatformFee>? platformFees = null)
    {
        platformFees ??= PilotPlatformFees;
        nodeBaseUrl ??= ComposeNodeBaseUrl;
        homeBaseUrl ??= ComposeHomeBaseUrl;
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

        static JsonWebKey AnswerJwk(ECDiffieHellman key)
        {
            var q = key.ExportParameters(false).Q;
            var jwk = new JsonWebKey { Kty = JsonWebAlgorithmsKeyTypes.EllipticCurve, Crv = "P-256", X = Base64UrlEncoder.Encode(q.X), Y = Base64UrlEncoder.Encode(q.Y), Use = JsonWebKeyUseNames.Enc, Alg = "ECDH-ES" };
            jwk.Kid = Base64UrlEncoder.Encode(jwk.ComputeJwkThumbprint());
            return jwk;
        }

        JsonElement RootElement(JsonWebKey jwk) => JsonSerializer.SerializeToElement(new { kty = jwk.Kty, n = jwk.N, e = jwk.E, kid = jwk.Kid, alg = jwk.Alg, use = "sig" });

        SigningCredentials Credentials(RSA rsa, JsonWebKey jwk) => new(new RsaSecurityKey(rsa) { KeyId = jwk.Kid }, SecurityAlgorithms.RsaSha256);

        // ADR-031: the operator publishes the mobile app and runs no traveller service. Its only trust material is
        // the wallet provider CA (ADR-027 decision 7, EC P-256), which certifies each home service's wallet provider.
        using var providerCaKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        File.WriteAllText(Path.Combine(directory, "operator-wallet-provider-ca.pem"), providerCaKey.ExportPkcs8PrivateKeyPem());
        var providerCa = CertificateFactory.CreateRoot(providerCaKey, "VNTI operator wallet provider CA (development)", now.AddMinutes(-5), now.AddYears(5));
        File.WriteAllText(Path.Combine(directory, "operator-wallet-provider-ca.crt"), providerCa.ExportCertificatePem());
        certificateRoots.Add(new TrustBundle.CertificateRoot(FederationProtocol.OperatorAuthority, CertificatePurposes.WalletProvider, [Convert.ToBase64String(providerCa.RawData)]));
        // ADR-032 A4: the operator root signs the platform fee schedule of each country, nothing else.
        WriteKey("operator-root.pem", out var operatorRoot);
        var operatorJwk = PublicJwk(operatorRoot);
        roots.Add(new TrustBundle.Root(FederationProtocol.OperatorAuthority, [RootElement(operatorJwk)]));
        var feeFiles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        // Android attestation roots the home services accept: Google's (real phones) and a development root for simulated devices in tests.
        using var androidTestKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var androidTestKeyPath = Path.Combine(directory, "android-test-attestation-root.pem");
        File.WriteAllText(androidTestKeyPath, androidTestKey.ExportPkcs8PrivateKeyPem());
        var androidTestRoot = CertificateFactory.CreateRoot(androidTestKey, "VNTI development Android attestation root", now.AddMinutes(-5), now.AddYears(5));
        var androidTestRootPath = Path.Combine(directory, "android-test-attestation-root.crt");
        File.WriteAllText(androidTestRootPath, androidTestRoot.ExportCertificatePem());
        var androidRootsPath = Path.Combine(directory, "android-attestation-roots.pem");
        File.WriteAllText(androidRootsPath, GoogleAndroidRoots() + androidTestRoot.ExportCertificatePem() + "\n");
        var android = new DevAndroidRoots(androidRootsPath, androidTestKeyPath, androidTestRootPath);

        var homes = new List<DevHome>();
        var nodes = new List<DevNode>();
        var verifiers = new List<DevVerifier>();
        var grants = CountryGrantFiles.Write(directory, countries);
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
            // ADR-037: the node's P-256 key for sealed destination answers, published in its entry with use "enc".
            using var answerKey = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
            var answerKeyPath = Path.Combine(directory, $"node-{lower}-answers-ec.pem");
            File.WriteAllText(answerKeyPath, answerKey.ExportPkcs8PrivateKeyPem());
            entries.Add(TrustEntryIssuer.Sign(country, FederationProtocol.NodeDeploymentId(country), country, [PublicJwk(federationKey), AnswerJwk(answerKey)], now.AddMinutes(-5), notAfter, Credentials(countryRoot, countryJwk)));
            nodes.Add(new DevNode(country, token, federation, credential, credentialEc, credentialChain, "dev1", Secret(32), Secret(32), Secret(32), Password(), Password(), answerKeyPath, Secret(32), grants[country]));

            // The country's traveller home service (ADR-031), in the directory under the same country root.
            var homeToken = WriteKey($"home-{lower}-token.pem", out _);
            var homeFederation = WriteKey($"home-{lower}-federation.pem", out var homeFederationKey);
            entries.Add(TrustEntryIssuer.Sign(country, FederationProtocol.HomeDeploymentId(country), country, [PublicJwk(homeFederationKey)], now.AddMinutes(-5), notAfter, Credentials(countryRoot, countryJwk)));
            using var providerKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            var providerKeyPath = Path.Combine(directory, $"home-{lower}-wallet-provider-ec.pem");
            File.WriteAllText(providerKeyPath, providerKey.ExportPkcs8PrivateKeyPem());
            var providerLeaf = CertificateFactory.CreateLeaf(providerCa, providerCaKey, providerKey, $"VNTI wallet provider {country} (development)", homeBaseUrl(country), now.AddMinutes(-5), notAfter);
            var providerChainPath = Path.Combine(directory, $"home-{lower}-wallet-provider-chain.pem");
            File.WriteAllText(providerChainPath, providerLeaf.ExportCertificatePem());
            if (platformFees.TryGetValue(country, out var fee))
            {
                var feePath = Path.Combine(directory, $"platform-fee-{lower}.jwt");
                File.WriteAllText(feePath, SignedDocument.Sign(FederationProtocol.PlatformFeeType, FederationProtocol.OperatorAuthority, JsonSerializer.SerializeToElement(fee, WebJson), now.AddMinutes(-5), null, Credentials(operatorRoot, operatorJwk)));
                feeFiles[country] = feePath;
            }

            homes.Add(new DevHome(country, homeToken, homeFederation, "dev1", Secret(32), Secret(32), Password(), providerKeyPath, providerChainPath));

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
        // O13: the country roots the mobile app builds in (public keys only); Vnti.Wallet.App.csproj picks this file up.
        File.WriteAllText(Path.Combine(directory, "app-pinned-roots.json"), new TrustBundle(roots.Where(r => r.Authority != FederationProtocol.OperatorAuthority).ToList(), []).ToJson());
        return new DevSecretSet(directory, bundlePath, homes, nodes, verifiers, android, feeFiles);
    }

    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    private static string GoogleAndroidRoots()
    {
        using var stream = typeof(DevSecrets).Assembly.GetManifestResourceStream("google-android-attestation-roots.pem")
            ?? throw new InvalidOperationException("The Google Android attestation roots resource is missing.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    public static string Secret(int bytes) => Convert.ToBase64String(RandomNumberGenerator.GetBytes(bytes));

    /// <summary>A random 20-character password (above the 15-character policy).</summary>
    /// <summary>ADR-079: a traveller password needs an upper case letter, a lower case letter, a number and a symbol.</summary>
    public static string TravellerPassword() => $"{Password()}-aA7";

    public static string Password() => RandomNumberGenerator.GetString("abcdefghijkmnpqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ23456789", 20);
}
