using System.Text;

namespace Vnti.DevSetup;

/// <summary>
/// The addresses a browser or phone uses for the local stack. By default the host's own browser (localhost) and,
/// for the nodes, the compose service names. With a public host (the computer's LAN address), every address a
/// phone follows (issuer URLs, sign-in, checkout, portal) uses that host and the published ports.
/// </summary>
public sealed record PublicUrls(string Portal, string Simulator, string Hub, Func<string, string> Node)
{
    public static PublicUrls Default { get; } = new("http://localhost:3000", "http://localhost:5300", DevSecrets.ComposeHubBaseUrl, DevSecrets.ComposeNodeBaseUrl);

    /// <summary>Published ports of docker-compose.yml: hub 5100, nodes from 5201 in the order given, simulators 5300, portal 3000.</summary>
    public static PublicUrls ForHost(string host, IReadOnlyList<string> countries) => new(
        $"http://{host}:3000",
        $"http://{host}:5300",
        $"http://{host}:5100",
        country => $"http://{host}:{5201 + IndexOf(countries, country)}");

    private static int IndexOf(IReadOnlyList<string> countries, string country)
    {
        for (var i = 0; i < countries.Count; i++)
        {
            if (string.Equals(countries[i], country, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        throw new ArgumentException($"{country} is not one of the generated countries", nameof(country));
    }
}

/// <summary>Writes one env file per service of the local docker compose stack, plus a readable credentials note.</summary>
public static class EnvFiles
{
    public const string ContainerSecretsDirectory = "/secrets";

    /// <summary>ICAO alpha-3 nationality code of each synthetic pilot country (ADR-028 home attestation).</summary>
    private static readonly Dictionary<string, string> PilotNationalities = new(StringComparer.OrdinalIgnoreCase) { ["SA"] = "SAU", ["AE"] = "ARE" };

    public static void Write(DevSecretSet set, string postgresPassword, PublicUrls? urls = null)
    {
        urls ??= PublicUrls.Default;
        string InContainer(string path) => $"{ContainerSecretsDirectory}/{Path.GetFileName(path)}";
        var nodes = set.Nodes;
        var connection = (string db) => $"Host=postgres;Port=5432;Database={db};Username=vnti;Password={postgresPassword}";

        var hub = new StringBuilder()
            .AppendLine("ASPNETCORE_ENVIRONMENT=Development")
            .AppendLine($"ConnectionStrings__Hub={connection("vnti_hub")}")
            .AppendLine($"ConnectionStrings__Vault={connection("vnti_vault")}")
            .AppendLine("Deployment__Issuer=https://hub.vnti.local")
            .AppendLine("Deployment__Audience=vnti-hub")
            .AppendLine($"Tokens__SigningKeyPemPath={InContainer(set.Hub.TokenKeyPath)}")
            .AppendLine($"Federation__SigningKeyPemPath={InContainer(set.Hub.FederationKeyPath)}")
            .AppendLine($"Federation__TrustBundlePath={InContainer(set.TrustBundlePath)}")
            .AppendLine($"Crypto__Vault__KeyId={set.Hub.FieldKeyId}")
            .AppendLine($"Crypto__Vault__FieldKey={set.Hub.FieldKey}")
            .AppendLine($"Crypto__Vault__LookupKey={set.Hub.LookupKey}")
            .AppendLine("Providers__SimulatorBaseUrl=http://simulators:8080/")
            .AppendLine($"Hub__TravellerPortalUrl={urls.Portal}")
            .AppendLine("Seed__Accounts__0__Email=reviewer@platform.vnti.test")
            .AppendLine($"Seed__Accounts__0__Password={set.Hub.ReviewerPassword}")
            .AppendLine("Seed__Accounts__0__Role=platform-reviewer")
            .AppendLine("Seed__Accounts__0__DisplayName=Platform reviewer")
            .AppendLine("Seed__Accounts__1__Email=reviewer2@platform.vnti.test")
            .AppendLine($"Seed__Accounts__1__Password={set.Hub.ReviewerPassword}")
            .AppendLine("Seed__Accounts__1__Role=platform-reviewer")
            .AppendLine("Seed__Accounts__1__DisplayName=Second platform reviewer")
            .AppendLine("Seed__Accounts__2__Email=admin@platform.vnti.test")
            .AppendLine($"Seed__Accounts__2__Password={set.Hub.ReviewerPassword}")
            .AppendLine("Seed__Accounts__2__Role=platform-admin")
            .AppendLine("Seed__Accounts__2__DisplayName=Platform administrator")
            .AppendLine("Seed__Accounts__3__Email=admin2@platform.vnti.test")
            .AppendLine($"Seed__Accounts__3__Password={set.Hub.ReviewerPassword}")
            .AppendLine("Seed__Accounts__3__Role=platform-admin")
            .AppendLine("Seed__Accounts__3__DisplayName=Second platform administrator")
            .AppendLine("Seed__TrustMaterialFromSimulator=true")
            .AppendLine($"WalletProvider__Issuer={urls.Hub}")
            .AppendLine($"WalletProvider__SigningKeyPemPath={InContainer(set.Hub.WalletProviderKeyPath)}")
            .AppendLine($"WalletProvider__CertificateChainPemPath={InContainer(set.Hub.WalletProviderChainPath)}")
            .AppendLine($"WalletProvider__AndroidRootsPemPath={InContainer(set.Hub.AndroidRootsPath)}")
            .AppendLine("WalletProvider__AllowSoftwareKeys=true")
            // Local only: development phones may have an unlocked bootloader; deployments keep the default (true).
            .AppendLine("WalletProvider__RequireVerifiedBoot=false");
        foreach (var node in nodes)
        {
            hub.AppendLine($"Federation__Peers__node-{node.Country}=http://node-{node.Country.ToLowerInvariant()}:8080");
            hub.AppendLine($"Wallet__CredentialIssuers__{node.Country}={urls.Node(node.Country)}");
        }

        File.WriteAllText(Path.Combine(set.Directory, "hub.env"), hub.ToString());

        foreach (var node in nodes)
        {
            var lower = node.Country.ToLowerInvariant();
            var env = new StringBuilder()
                .AppendLine("ASPNETCORE_ENVIRONMENT=Development")
                .AppendLine($"ConnectionStrings__Node={connection($"vnti_node_{lower}")}")
                .AppendLine($"Deployment__Issuer=https://node-{lower}.vnti.local")
                .AppendLine($"Deployment__Audience=vnti-node-{lower}")
                .AppendLine($"Deployment__CountryCode={node.Country}")
                .AppendLine($"Node__PublicBaseUrl={urls.Node(node.Country)}")
                .AppendLine($"Node__PaymentReturnUrl={urls.Portal}/applications")
                .AppendLine($"Tokens__SigningKeyPemPath={InContainer(node.TokenKeyPath)}")
                .AppendLine($"Credentials__SigningKeyPemPath={InContainer(node.CredentialKeyPath)}")
                .AppendLine($"Credentials__EcSigningKeyPemPath={InContainer(node.CredentialEcKeyPath)}")
                .AppendLine($"Credentials__CertificateChainPemPath={InContainer(node.CredentialChainPath)}")
                .AppendLine($"Federation__SigningKeyPemPath={InContainer(node.FederationKeyPath)}")
                .AppendLine($"Federation__TrustBundlePath={InContainer(set.TrustBundlePath)}")
                .AppendLine("Federation__Peers__hub=http://hub:8080")
                .AppendLine($"Crypto__Node__KeyId={node.FieldKeyId}")
                .AppendLine($"Crypto__Node__FieldKey={node.FieldKey}")
                .AppendLine($"Crypto__Node__LookupKey={node.LookupKey}")
                .AppendLine($"Payments__WebhookSecret={node.WebhookSecret}")
                .AppendLine("Providers__SimulatorBaseUrl=http://simulators:8080/")
                .AppendLine("Seed__SampleProducts=true")
                .AppendLine("Wallet__MinimumKeyStorage=software")
                .AppendLine($"Wallet__HubSignInUrl={urls.Portal}/wallet/authorize")
                .AppendLine($"Seed__Accounts__0__Email=supervisor@{lower}.vnti.test")
                .AppendLine($"Seed__Accounts__0__Password={node.SupervisorPassword}")
                .AppendLine("Seed__Accounts__0__Role=supervisor")
                .AppendLine($"Seed__Accounts__0__DisplayName=Supervisor {node.Country}")
                .AppendLine($"Seed__Accounts__1__Email=officer@{lower}.vnti.test")
                .AppendLine($"Seed__Accounts__1__Password={node.OfficerPassword}")
                .AppendLine("Seed__Accounts__1__Role=officer")
                .AppendLine($"Seed__Accounts__1__DisplayName=Officer {node.Country}")
                .AppendLine($"Seed__Accounts__2__Email=supervisor2@{lower}.vnti.test")
                .AppendLine($"Seed__Accounts__2__Password={node.SupervisorPassword}")
                .AppendLine("Seed__Accounts__2__Role=supervisor")
                .AppendLine($"Seed__Accounts__2__DisplayName=Second supervisor {node.Country}")
                .AppendLine($"Seed__Accounts__3__Email=admin@{lower}.vnti.test")
                .AppendLine($"Seed__Accounts__3__Password={node.SupervisorPassword}")
                .AppendLine("Seed__Accounts__3__Role=country-admin")
                .AppendLine($"Seed__Accounts__3__DisplayName=Country administrator {node.Country}");
            // ADR-028: the local pilot countries attest their own (synthetic) citizens and describe synthetic fast-track lanes.
            if (PilotNationalities.TryGetValue(node.Country, out var nationality))
            {
                env.AppendLine("Node__Programme__HomeAttestation=true")
                    .AppendLine($"Node__Programme__NationalityCode={nationality}")
                    .AppendLine($"Node__Programme__FastTrackLanes=Synthetic fast-track lanes at {node.Country} international airports (pilot only)");
            }

            var index = 0;
            foreach (var verifier in set.Verifiers.Where(v => v.Country == node.Country))
            {
                env.AppendLine($"Seed__Verifiers__{index}__ClientId={verifier.ClientId}")
                    .AppendLine($"Seed__Verifiers__{index}__Name={verifier.Name}")
                    .AppendLine($"Seed__Verifiers__{index}__ClaimSet={verifier.ClaimSet}")
                    .AppendLine($"Seed__Verifiers__{index}__PublicJwkPath={InContainer(verifier.PublicJwkPath)}");
                index++;
            }

            File.WriteAllText(Path.Combine(set.Directory, $"node-{lower}.env"), env.ToString());
        }

        var simulators = new StringBuilder()
            .AppendLine("ASPNETCORE_ENVIRONMENT=Development")
            .AppendLine($"Simulator__PublicBaseUrl={urls.Simulator}")
            .AppendLine("Simulator__HubUrl=http://hub:8080");
        var v = 0;
        foreach (var node in nodes)
        {
            simulators.AppendLine($"Simulator__WebhookSecrets__{node.Country}={node.WebhookSecret}");
            simulators.AppendLine($"Simulator__Nodes__{node.Country}=http://node-{node.Country.ToLowerInvariant()}:8080");
        }

        foreach (var verifier in set.Verifiers)
        {
            simulators.AppendLine($"Simulator__Verifiers__{v}__ClientId={verifier.ClientId}")
                .AppendLine($"Simulator__Verifiers__{v}__Country={verifier.Country}")
                .AppendLine($"Simulator__Verifiers__{v}__ClaimSet={verifier.ClaimSet}")
                .AppendLine($"Simulator__Verifiers__{v}__Name={verifier.Name}")
                .AppendLine($"Simulator__Verifiers__{v}__KeyPath={InContainer(verifier.PrivateKeyPath)}");
            v++;
        }

        File.WriteAllText(Path.Combine(set.Directory, "simulators.env"), simulators.ToString());
        File.WriteAllText(Path.Combine(set.Directory, "postgres-password"), postgresPassword);
        File.WriteAllText(Path.Combine(set.Directory, "postgres.env"), $"POSTGRES_USER=vnti\nPOSTGRES_PASSWORD={postgresPassword}\nPOSTGRES_DB=vnti_hub\n");
        File.WriteAllText(Path.Combine(set.Directory, "migrator.env"), $"VNTI_POSTGRES_HOST=postgres\nVNTI_POSTGRES_PASSWORD={postgresPassword}\nVNTI_COUNTRIES={string.Join(',', nodes.Select(n => n.Country))}\n");

        var notes = new StringBuilder()
            .AppendLine("VNTI local stack: development sign-ins (synthetic, local only, regenerate any time).")
            .AppendLine()
            .AppendLine($"Platform reviewers (ops console, http://localhost:5400): reviewer@platform.vnti.test and reviewer2@platform.vnti.test / {set.Hub.ReviewerPassword}")
            .AppendLine($"Platform administrators (ops console: trust store, users): admin@platform.vnti.test and admin2@platform.vnti.test / {set.Hub.ReviewerPassword}");
        foreach (var node in nodes)
        {
            var lower = node.Country.ToLowerInvariant();
            notes.AppendLine($"Node {node.Country} supervisors (government portal): supervisor@{lower}.vnti.test and supervisor2@{lower}.vnti.test / {node.SupervisorPassword}")
                .AppendLine($"Node {node.Country} officer (government portal):    officer@{lower}.vnti.test / {node.OfficerPassword}")
                .AppendLine($"Node {node.Country} country administrator (government portal: users, products): admin@{lower}.vnti.test / {node.SupervisorPassword}");
        }

        notes.AppendLine().AppendLine("Travellers register themselves in the traveller portal (http://localhost:3000); verification codes appear in the simulator mailbox (http://localhost:5300/mailbox).");
        File.WriteAllText(Path.Combine(set.Directory, "credentials.txt"), notes.ToString());
    }
}
