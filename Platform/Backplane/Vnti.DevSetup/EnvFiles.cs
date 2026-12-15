using System.Text;

namespace Vnti.DevSetup;

/// <summary>
/// The addresses a browser or phone uses for the local stack. By default the host's own browser (localhost) and,
/// for the home services and nodes, the compose service names. With a public host (the computer's LAN address),
/// every address a phone follows (issuer URLs, sign-in, checkout, portal) uses that host and the published ports.
/// </summary>
public sealed record PublicUrls(Func<string, string> Portal, string Simulator, Func<string, string> Home, Func<string, string> Node)
{
    /// <summary>Published ports of docker-compose.yml, by the order the countries are given (ADR-031: one home service per country).</summary>
    public static int PortalPort(int index) => index == 0 ? 3000 : 3002 + index;

    public static int HomePort(int index) => 5101 + index;

    public static int NodePort(int index) => 5201 + index;

    public static int OpsConsolePort(int index) => 5400 + index;

    public static PublicUrls Default(IReadOnlyList<string> countries) => new(
        country => $"http://localhost:{PortalPort(IndexOf(countries, country))}",
        "http://localhost:5300",
        DevSecrets.ComposeHomeBaseUrl,
        DevSecrets.ComposeNodeBaseUrl);

    public static PublicUrls ForHost(string host, IReadOnlyList<string> countries) => new(
        country => $"http://{host}:{PortalPort(IndexOf(countries, country))}",
        $"http://{host}:5300",
        country => $"http://{host}:{HomePort(IndexOf(countries, country))}",
        country => $"http://{host}:{NodePort(IndexOf(countries, country))}");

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

    /// <summary>The nationality code of a generated country: the pilot table, else a synthetic code (X + the alpha-2 code).</summary>
    public static string Nationality(string country) => PilotNationalities.TryGetValue(country, out var code) ? code : $"X{country.ToUpperInvariant()}";

    public static void Write(DevSecretSet set, string postgresPassword, PublicUrls? urls = null)
    {
        var countries = set.Nodes.Select(n => n.Country).ToList();
        urls ??= PublicUrls.Default(countries);
        string InContainer(string path) => $"{ContainerSecretsDirectory}/{Path.GetFileName(path)}";
        var nodes = set.Nodes;
        var connection = (string db) => $"Host=postgres;Port=5432;Database={db};Username=vnti;Password={postgresPassword}";

        // ADR-031: one traveller home service per country, no Hub.
        foreach (var home in set.Homes)
        {
            var lower = home.Country.ToLowerInvariant();
            var env = new StringBuilder()
                .AppendLine("ASPNETCORE_ENVIRONMENT=Development")
                .AppendLine($"ConnectionStrings__Hub={connection($"vnti_home_{lower}")}")
                .AppendLine($"ConnectionStrings__Vault={connection($"vnti_vault_{lower}")}")
                .AppendLine($"Deployment__Issuer=https://home-{lower}.vnti.local")
                .AppendLine($"Deployment__Audience=vnti-home-{lower}")
                .AppendLine($"Deployment__CountryCode={home.Country}")
                .AppendLine($"Home__NationalityCode={Nationality(home.Country)}")
                .AppendLine($"Tokens__SigningKeyPemPath={InContainer(home.TokenKeyPath)}")
                .AppendLine($"Federation__SigningKeyPemPath={InContainer(home.FederationKeyPath)}")
                .AppendLine($"Federation__TrustBundlePath={InContainer(set.TrustBundlePath)}")
                .AppendLine($"Crypto__Vault__KeyId={home.FieldKeyId}")
                .AppendLine($"Crypto__Vault__FieldKey={home.FieldKey}")
                .AppendLine($"Crypto__Vault__LookupKey={home.LookupKey}")
                .AppendLine("Providers__SimulatorBaseUrl=http://simulators:8080/")
                .AppendLine($"Hub__TravellerPortalUrl={urls.Portal(home.Country)}")
                .AppendLine($"Seed__Accounts__0__Email=reviewer@home-{lower}.vnti.test")
                .AppendLine($"Seed__Accounts__0__Password={home.ReviewerPassword}")
                .AppendLine("Seed__Accounts__0__Role=platform-reviewer")
                .AppendLine($"Seed__Accounts__0__DisplayName=Traveller service reviewer {home.Country}")
                .AppendLine($"Seed__Accounts__1__Email=reviewer2@home-{lower}.vnti.test")
                .AppendLine($"Seed__Accounts__1__Password={home.ReviewerPassword}")
                .AppendLine("Seed__Accounts__1__Role=platform-reviewer")
                .AppendLine($"Seed__Accounts__1__DisplayName=Second traveller service reviewer {home.Country}")
                .AppendLine($"Seed__Accounts__2__Email=admin@home-{lower}.vnti.test")
                .AppendLine($"Seed__Accounts__2__Password={home.ReviewerPassword}")
                .AppendLine("Seed__Accounts__2__Role=platform-admin")
                .AppendLine($"Seed__Accounts__2__DisplayName=Traveller service administrator {home.Country}")
                .AppendLine($"Seed__Accounts__3__Email=admin2@home-{lower}.vnti.test")
                .AppendLine($"Seed__Accounts__3__Password={home.ReviewerPassword}")
                .AppendLine("Seed__Accounts__3__Role=platform-admin")
                .AppendLine($"Seed__Accounts__3__DisplayName=Second traveller service administrator {home.Country}")
                .AppendLine("Seed__TrustMaterialFromSimulator=true")
                .AppendLine($"WalletProvider__Issuer={urls.Home(home.Country)}")
                .AppendLine($"WalletProvider__SigningKeyPemPath={InContainer(home.WalletProviderKeyPath)}")
                .AppendLine($"WalletProvider__CertificateChainPemPath={InContainer(home.WalletProviderChainPath)}")
                .AppendLine($"WalletProvider__AndroidRootsPemPath={InContainer(set.Android.RootsPath)}")
                .AppendLine("WalletProvider__AllowSoftwareKeys=true")
                // Local only: development phones may have an unlocked bootloader; deployments keep the default (true).
                .AppendLine("WalletProvider__RequireVerifiedBoot=false");
            foreach (var node in nodes)
            {
                env.AppendLine($"Federation__Peers__node-{node.Country}=http://node-{node.Country.ToLowerInvariant()}:8080");
                env.AppendLine($"Wallet__CredentialIssuers__{node.Country}={urls.Node(node.Country)}");
            }

            File.WriteAllText(Path.Combine(set.Directory, $"home-{lower}.env"), env.ToString());
        }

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
                .AppendLine($"Node__PaymentReturnUrl={urls.Portal(node.Country)}/applications")
                .AppendLine($"Tokens__SigningKeyPemPath={InContainer(node.TokenKeyPath)}")
                .AppendLine($"Credentials__SigningKeyPemPath={InContainer(node.CredentialKeyPath)}")
                .AppendLine($"Credentials__EcSigningKeyPemPath={InContainer(node.CredentialEcKeyPath)}")
                .AppendLine($"Credentials__CertificateChainPemPath={InContainer(node.CredentialChainPath)}")
                .AppendLine($"Federation__SigningKeyPemPath={InContainer(node.FederationKeyPath)}")
                .AppendLine($"Federation__TrustBundlePath={InContainer(set.TrustBundlePath)}")
                .AppendLine($"Crypto__Node__KeyId={node.FieldKeyId}")
                .AppendLine($"Crypto__Node__FieldKey={node.FieldKey}")
                .AppendLine($"Crypto__Node__LookupKey={node.LookupKey}")
                .AppendLine($"Payments__WebhookSecret={node.WebhookSecret}")
                .AppendLine($"Payments__PlatformFeeSchedulePath={(set.PlatformFees.TryGetValue(node.Country, out var fee) ? InContainer(fee) : string.Empty)}")
                .AppendLine("Providers__SimulatorBaseUrl=http://simulators:8080/")
                .AppendLine("Seed__SampleProducts=true")
                .AppendLine("Wallet__MinimumKeyStorage=software")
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
            // ADR-031: every member's home service may send applications here and receives status and publications.
            foreach (var home in set.Homes)
            {
                env.AppendLine($"Federation__Peers__home-{home.Country}=http://home-{home.Country.ToLowerInvariant()}:8080")
                    .AppendLine($"Wallet__HomeSignInUrls__{home.Country}={urls.Portal(home.Country)}/wallet/authorize")
                    .AppendLine($"Node__PaymentReturnUrls__{home.Country}={urls.Portal(home.Country)}/applications");
            }

            // ADR-028: the local pilot countries attest their own (synthetic) citizens and describe synthetic fast-track lanes.
            // ADR-031: every node publishes its nationality code, so home services can apply the nationality rule.
            env.AppendLine($"Node__Programme__NationalityCode={Nationality(node.Country)}");
            if (PilotNationalities.ContainsKey(node.Country))
            {
                env.AppendLine("Node__Programme__HomeAttestation=true")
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
            .AppendLine($"Simulator__Seed__Countries={string.Join(',', countries)}");
        var v = 0;
        foreach (var node in nodes)
        {
            simulators.AppendLine($"Simulator__WebhookSecrets__{node.Country}={node.WebhookSecret}");
            simulators.AppendLine($"Simulator__Nodes__{node.Country}=http://node-{node.Country.ToLowerInvariant()}:8080");
            simulators.AppendLine($"Simulator__Homes__{node.Country}=http://home-{node.Country.ToLowerInvariant()}:8080");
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
        File.WriteAllText(Path.Combine(set.Directory, "postgres.env"), $"POSTGRES_USER=vnti\nPOSTGRES_PASSWORD={postgresPassword}\nPOSTGRES_DB=vnti_home_{countries[0].ToLowerInvariant()}\n");
        File.WriteAllText(Path.Combine(set.Directory, "migrator.env"), $"VNTI_POSTGRES_HOST=postgres\nVNTI_POSTGRES_PASSWORD={postgresPassword}\nVNTI_COUNTRIES={string.Join(',', nodes.Select(n => n.Country))}\n");

        var notes = new StringBuilder()
            .AppendLine("VNTI local stack: development sign-ins (synthetic, local only, regenerate any time).")
            .AppendLine();
        foreach (var node in nodes)
        {
            var lower = node.Country.ToLowerInvariant();
            var index = countries.IndexOf(node.Country);
            var home = set.Home(node.Country);
            notes.AppendLine($"Home {node.Country} reviewers (ops console, http://localhost:{PublicUrls.OpsConsolePort(index)}): reviewer@home-{lower}.vnti.test and reviewer2@home-{lower}.vnti.test / {home.ReviewerPassword}")
                .AppendLine($"Home {node.Country} administrators (ops console: trust store, users): admin@home-{lower}.vnti.test and admin2@home-{lower}.vnti.test / {home.ReviewerPassword}")
                .AppendLine($"Home {node.Country} traveller portal: http://localhost:{PublicUrls.PortalPort(index)}");
            notes.AppendLine($"Node {node.Country} supervisors (government portal): supervisor@{lower}.vnti.test and supervisor2@{lower}.vnti.test / {node.SupervisorPassword}")
                .AppendLine($"Node {node.Country} officer (government portal):    officer@{lower}.vnti.test / {node.OfficerPassword}")
                .AppendLine($"Node {node.Country} country administrator (government portal: users, products): admin@{lower}.vnti.test / {node.SupervisorPassword}");
        }

        notes.AppendLine().AppendLine("Travellers register themselves in their own country's traveller portal (a non-member national: the member country they visited last); verification codes appear in the simulator mailbox (http://localhost:5300/mailbox).");
        File.WriteAllText(Path.Combine(set.Directory, "credentials.txt"), notes.ToString());
    }
}
