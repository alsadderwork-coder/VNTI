using System.Text;

namespace Vnti.Admin.DevSetup;

/// <summary>
/// The addresses a browser or phone uses for the local stack. By default the host's own browser (localhost) and,
/// for the home services and nodes, the compose service names. With a public host (the computer's LAN address),
/// every address a phone follows (issuer URLs, sign-in, checkout, portal) uses that host and the published ports.
/// </summary>
public sealed record PublicUrls(Func<string, string> Portal, string Simulator, Func<string, string> Home, Func<string, string> Node, string EnvironmentName = "Development", string? TrustedProxyNetwork = null)
{
    /// <summary>
    /// The docker network of the hosted stack (Platform/Cloud/docker-compose.hosted.yml). The APIs trust
    /// X-Forwarded-For and X-Forwarded-Proto only from it, that is from the reverse proxy and the portals.
    /// </summary>
    public const string HostedNetwork = "172.31.240.0/24";

    /// <summary>The host names a hosted stack serves under its domain, per country and for the simulators.</summary>
    public static string TravellerHost(string country, string domain) => $"travel-{country.ToLowerInvariant()}.{domain}";

    public static string GovernmentHost(string country, string domain) => $"gov-{country.ToLowerInvariant()}.{domain}";

    public static string HomeHost(string country, string domain) => $"home-{country.ToLowerInvariant()}.{domain}";

    public static string NodeHost(string country, string domain) => $"node-{country.ToLowerInvariant()}.{domain}";

    public static string SimulatorHost(string domain) => $"sim.{domain}";

    /// <summary>
    /// Published ports of docker-compose.yml, by the country's slot (ADR-031: one home service per country). A demo
    /// country keeps its place in <see cref="DemoCountries.All"/> whatever list is generated, so its ports match the
    /// compose file in every profile; any other country takes its place in the generated list.
    /// </summary>
    /// Slots 0 to 8 (the Caribbean countries and Jordan) keep their original ports; from slot 9 (the African countries,
    /// 18 December 2026) traveller portals take 3101 up, home services 5121 up and nodes 5221 up, so no range overlaps
    /// the government portals (3001, 3002, 3011 to 3017, 3111 up) or the integration hosts (5111 to 5119, 5131 up;
    /// 5211 to 5219, 5231 up).
    public static int PortalPort(int index) => index switch { 0 => 3000, < 9 => 3002 + index, _ => 3101 + index - 9 };

    public static int HomePort(int index) => index < 9 ? 5101 + index : 5121 + index - 9;

    public static int NodePort(int index) => index < 9 ? 5201 + index : 5221 + index - 9;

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

    /// <summary>
    /// A hosted demo (deployment/hostinger.md): every address is https on a subdomain of one domain, served by the
    /// reverse proxy. The services run as Staging: no developer exception pages, demo seeding still on.
    /// </summary>
    public static PublicUrls ForDomain(string domain) => new(
        country => $"https://{TravellerHost(country, domain)}",
        $"https://{SimulatorHost(domain)}",
        country => $"https://{HomeHost(country, domain)}",
        country => $"https://{NodeHost(country, domain)}",
        "Staging",
        HostedNetwork);

    public static int Slot(IReadOnlyList<string> countries, string country) => IndexOf(countries, country);

    private static int IndexOf(IReadOnlyList<string> countries, string country)
    {
        var demo = DemoCountries.All.Select(c => c.Code).ToList().FindIndex(c => string.Equals(c, country, StringComparison.OrdinalIgnoreCase));
        if (demo >= 0 && countries.Any(c => string.Equals(c, country, StringComparison.OrdinalIgnoreCase)))
        {
            return demo;
        }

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

    /// <summary>ADR-075: the start of the line that lets a local stack, and no other, compare with a chip it cannot verify.</summary>
    public const string CompareUnverifiedChips = "Home__IdentityCapture__CompareUnverifiedChips=";

    /// <summary>ADR-093: the simulated national register may receive the passport, which the question about fines needs.</summary>
    public const string NationalRegisterPersonalData = "Workflow__Connections__national-register__PersonalData=";

    /// <summary>The nationality code of a generated country: the demo table, else a synthetic code (X + the alpha-2 code).</summary>
    public static string Nationality(string country) => DemoCountries.Find(country)?.Nationality ?? $"X{country.ToUpperInvariant()}";

    /// <summary>ADR-058: the local RustFS root key and the settings every home and node gets (one bucket per deployment).</summary>
    public const string RustFsAccessKey = "vnti-local";

    public static string ObjectStorageLines(string rustFsSecret) =>
        $"ObjectStorage__Enabled=true\nObjectStorage__ServiceUrl=http://rustfs:9000\nObjectStorage__AccessKey={RustFsAccessKey}\nObjectStorage__SecretKey={rustFsSecret}\n";

    /// <summary>Read by the rustfs container through RUSTFS_ACCESS_KEY_FILE and RUSTFS_SECRET_KEY_FILE.</summary>
    public const string RustFsSecretFile = "rustfs-secret-key";

    public static void WriteRustFs(string directory, string rustFsSecret)
    {
        File.WriteAllText(Path.Combine(directory, "rustfs-access-key"), RustFsAccessKey);
        File.WriteAllText(Path.Combine(directory, RustFsSecretFile), rustFsSecret);
    }

    public static void Write(DevSecretSet set, string postgresPassword, PublicUrls? urls = null)
    {
        var rustFsSecret = DevSecrets.Password();
        WriteRustFs(set.Directory, rustFsSecret);
        var countries = set.Nodes.Select(n => n.Country).ToList();
        urls ??= PublicUrls.Default(countries);
        string InContainer(string path) => $"{ContainerSecretsDirectory}/{Path.GetFileName(path)}";
        var nodes = set.Nodes;
        var connection = (string db) => $"Host=postgres;Port=5432;Database={db};Username=vnti;Password={postgresPassword}";

        // ADR-031: one traveller home service per country, no central hub.
        foreach (var home in set.Homes)
        {
            var lower = home.Country.ToLowerInvariant();
            var env = new StringBuilder()
                .AppendLine($"ASPNETCORE_ENVIRONMENT={urls.EnvironmentName}")
                .AppendLine($"ConnectionStrings__Home={connection($"vnti_home_{lower}")}")
                .AppendLine($"ConnectionStrings__Vault={connection($"vnti_vault_{lower}")}")
                .AppendLine($"Deployment__Issuer=https://home-{lower}.vnti.local")
                .AppendLine($"Deployment__Audience=vnti-home-{lower}")
                .AppendLine($"Deployment__CountryCode={home.Country}")
                .AppendLine("Deployment__Role=Home")
                // ADR-052: the country's staff sign in at the node; this home service accepts their tokens for citizen profile work.
                .AppendLine($"Home__CountryStaff__Issuer=https://node-{lower}.vnti.local")
                .AppendLine($"Home__CountryStaff__Audience=vnti-node-{lower}")
                .AppendLine($"Home__CountryStaff__JwksUrl={DevSecrets.ComposeNodeBaseUrl(home.Country)}/.well-known/jwks.json")
                .AppendLine($"Business__Address={DevSecrets.ComposeBusinessUrl(home.Country)}")
                .AppendLine($"Business__ApiKey={set.Nodes.Single(n => n.Country == home.Country).BusinessApiKey}")
                .AppendLine($"Home__NationalityCode={Nationality(home.Country)}")
                // ADR-037: per home country; the demo seals answers in Jamaica only, so both behaviours can be shown.
                .AppendLine($"Home__SealedAnswers={(home.Country == "JM" ? "true" : "false")}")
                .AppendLine($"Tokens__SigningKeyPemPath={InContainer(home.TokenKeyPath)}")
                .AppendLine($"Federation__SigningKeyPemPath={InContainer(home.FederationKeyPath)}")
                .AppendLine($"Federation__TrustBundlePath={InContainer(set.TrustBundlePath)}")
                .AppendLine($"Crypto__Vault__KeyId={home.FieldKeyId}")
                .AppendLine($"Crypto__Vault__FieldKey={home.FieldKey}")
                .AppendLine($"Crypto__Vault__LookupKey={home.LookupKey}")
                .AppendLine("Providers__SimulatorBaseUrl=http://simulators:8080/")
                .AppendLine($"Home__TravellerPortalUrl={urls.Portal(home.Country)}")
                .AppendLine("Programme__PhysicalCard__Enabled=true")
                // ADR-082: no Google issuer account here, so Add to Google Wallet opens the simulator's page.
                .AppendLine($"PhoneWallet__SimulatorUrl={urls.Simulator}")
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
                // ADR-057: the simulator's synthetic PKD download point is the one PKD host of the local and demo stacks.
                .AppendLine("TrustStore__Pkd__AllowedHosts__0=simulators")
                .AppendLine("TrustStore__Pkd__AllowHttp=true")
                .Append(ObjectStorageLines(rustFsSecret))
                .AppendLine($"WalletProvider__Issuer={urls.Home(home.Country)}")
                .AppendLine($"WalletProvider__SigningKeyPemPath={InContainer(home.WalletProviderKeyPath)}")
                .AppendLine($"WalletProvider__CertificateChainPemPath={InContainer(home.WalletProviderChainPath)}")
                .AppendLine($"WalletProvider__AndroidRootsPemPath={InContainer(set.Android.RootsPath)}")
                .AppendLine("WalletProvider__AllowSoftwareKeys=true")
                // Local only: development phones may have an unlocked bootloader; deployments keep the default (true).
                .AppendLine("WalletProvider__RequireVerifiedBoot=false");
            if (urls.EnvironmentName == "Development")
            {
                env.AppendLine($"{CompareUnverifiedChips}true");
            }

            foreach (var node in nodes)
            {
                env.AppendLine($"Federation__Peers__node-{node.Country}={DevSecrets.ComposeIntegrationUrl("node", node.Country)}");
                env.AppendLine($"Wallet__CredentialIssuers__{node.Country}={urls.Node(node.Country)}");
            }

            if (urls.TrustedProxyNetwork is { } homeProxies)
            {
                env.AppendLine($"ForwardedHeaders__TrustedNetworks__0={homeProxies}");
            }

            File.WriteAllText(Path.Combine(set.Directory, $"home-{lower}.env"), env.ToString());
        }

        foreach (var node in nodes)
        {
            var lower = node.Country.ToLowerInvariant();
            var env = new StringBuilder()
                .AppendLine($"ASPNETCORE_ENVIRONMENT={urls.EnvironmentName}")
                .AppendLine($"ConnectionStrings__Node={connection($"vnti_node_{lower}")}")
                .AppendLine($"Deployment__Issuer=https://node-{lower}.vnti.local")
                .AppendLine($"Deployment__Audience=vnti-node-{lower}")
                .AppendLine($"Deployment__CountryCode={node.Country}")
                .AppendLine("Deployment__Role=Node")
                .AppendLine($"Business__Address={DevSecrets.ComposeBusinessUrl(node.Country)}")
                .AppendLine($"Business__ApiKey={node.BusinessApiKey}")
                .AppendLine($"Node__PublicBaseUrl={urls.Node(node.Country)}")
                // ADR-044: payment webhooks, identity callbacks and verifier tokens go to the integration host.
                .AppendLine($"Node__IntegrationBaseUrl={DevSecrets.ComposeIntegrationUrl("node", node.Country)}")
                .AppendLine($"Node__PaymentReturnUrl={urls.Portal(node.Country)}/applications")
                // ADR-051: published in the country profile, so the "Choose your country" page can send people here.
                .AppendLine($"Node__Programme__TravellerPortalUrl={urls.Portal(node.Country)}")
                .AppendLine($"Tokens__SigningKeyPemPath={InContainer(node.TokenKeyPath)}")
                .AppendLine($"Credentials__SigningKeyPemPath={InContainer(node.CredentialKeyPath)}")
                .AppendLine($"Credentials__EcSigningKeyPemPath={InContainer(node.CredentialEcKeyPath)}")
                .AppendLine($"Credentials__CertificateChainPemPath={InContainer(node.CredentialChainPath)}")
                .AppendLine($"Federation__SigningKeyPemPath={InContainer(node.FederationKeyPath)}")
                .AppendLine($"Federation__AnswerKeyPemPath={InContainer(node.AnswerKeyPath)}")
                .AppendLine($"Federation__TrustBundlePath={InContainer(set.TrustBundlePath)}")
                .AppendLine($"Crypto__Node__KeyId={node.FieldKeyId}")
                .AppendLine($"Crypto__Node__FieldKey={node.FieldKey}")
                .AppendLine($"Crypto__Node__LookupKey={node.LookupKey}")
                .Append(ObjectStorageLines(rustFsSecret))
                .AppendLine($"Payments__WebhookSecret={node.WebhookSecret}")
                .AppendLine($"Payments__PlatformFeeSchedulePath={(set.PlatformFees.TryGetValue(node.Country, out var fee) ? InContainer(fee) : string.Empty)}")
                .AppendLine("Providers__SimulatorBaseUrl=http://simulators:8080/")
                // ADR-038 D3: one named connection for HTTP steps, pointing at the simulated national register; no secret. ADR-093: it also answers about fines, for which it gets the passport.
                .AppendLine($"Workflow__Connections__national-register__BaseUrl=http://simulators:8080/national/v1/{node.Country}/")
                .AppendLine("Workflow__Connections__national-register__Description=Simulated national register (demo)")
                .AppendLine($"{NationalRegisterPersonalData}true")
                .AppendLine("Workflow__AllowedHosts__0=simulators")
                .AppendLine("Seed__SampleProducts=true")
                .AppendLine("Seed__CountryPack=true")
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
            // ADR-052: citizen profile staff are the country's own staff accounts, with the profile roles (two of each, for dual control).
            string[][] profileStaff =
            [
                [$"reviewer@{lower}.vnti.test", "profile-reviewer", $"Citizen profile reviewer {node.Country}"],
                [$"reviewer2@{lower}.vnti.test", "profile-reviewer", $"Second citizen profile reviewer {node.Country}"],
                [$"profiles-admin@{lower}.vnti.test", "profile-admin", $"Citizen profile administrator {node.Country}"],
                [$"profiles-admin2@{lower}.vnti.test", "profile-admin", $"Second citizen profile administrator {node.Country}"],
                // Ahmad 18 Dec 2026: one technical administrator per country, holding every staff permission of the country.
                [$"technical-admin@{lower}.vnti.test", "technical-admin", $"Technical Admin {node.Country}"],
            ];
            for (var i = 0; i < profileStaff.Length; i++)
            {
                var slot = 5 + i;
                env.AppendLine($"Seed__Accounts__{slot}__Email={profileStaff[i][0]}")
                    .AppendLine($"Seed__Accounts__{slot}__Password={node.SupervisorPassword}")
                    .AppendLine($"Seed__Accounts__{slot}__Role={profileStaff[i][1]}")
                    .AppendLine($"Seed__Accounts__{slot}__DisplayName={profileStaff[i][2]}");
            }

            foreach (var (key, value) in CountryGrantFiles.SecondAdministrator(node.Country, node.SupervisorPassword).Concat(CountryGrantFiles.Settings(node.Country, countries)))
            {
                env.AppendLine($"{key}={value}");
            }

            // ADR-031: every member's home service may send applications here and receives status and publications.
            foreach (var home in set.Homes)
            {
                env.AppendLine($"Federation__Peers__home-{home.Country}={DevSecrets.ComposeIntegrationUrl("home", home.Country)}")
                    .AppendLine($"Wallet__HomeSignInUrls__{home.Country}={urls.Portal(home.Country)}/wallet/authorize")
                    .AppendLine($"Node__PaymentReturnUrls__{home.Country}={urls.Portal(home.Country)}/applications");
            }

            // ADR-028, ADR-031, ADR-033: programme (nationality code, participation, lane recognition) and the
            // synthetic legal-basis register, with an exchange instrument for every other generated member.
            foreach (var (key, value) in DemoCountries.ProgrammeSettings(node.Country, countries).Concat(DemoCountries.LegalBasisSettings(node.Country, countries)))
            {
                env.AppendLine($"{key.Replace(":", "__", StringComparison.Ordinal)}={value}");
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

            if (urls.TrustedProxyNetwork is { } nodeProxies)
            {
                env.AppendLine($"ForwardedHeaders__TrustedNetworks__0={nodeProxies}");
            }

            File.WriteAllText(Path.Combine(set.Directory, $"node-{lower}.env"), env.ToString());
        }

        var simulators = new StringBuilder()
            .AppendLine($"ASPNETCORE_ENVIRONMENT={urls.EnvironmentName}")
            .AppendLine($"Simulator__PublicBaseUrl={urls.Simulator}")
            .AppendLine($"Simulator__Seed__Countries={string.Join(',', countries)}");
        if (countries.Contains("JO", StringComparer.OrdinalIgnoreCase) && urls.EnvironmentName == "Development")
        {
            // ADR-050: Jordan's simulated civil register and PKD page, in the simulators' own database. Local stack only:
            // the page may hold real personal data, so a hosted demo (Staging) does not get it.
            simulators.AppendLine("Simulator__CivilRegister__Country=JOR")
                .AppendLine("Simulator__CivilRegister__Enabled=true")
                .AppendLine("Simulator__CivilRegister__Enforce=true")
                .AppendLine($"Simulator__CivilRegister__ConnectionString={connection("vnti_simulation")}");
        }

        var v = 0;
        foreach (var node in nodes)
        {
            simulators.AppendLine($"Simulator__WebhookSecrets__{node.Country}={node.WebhookSecret}");
            simulators.AppendLine($"Simulator__Nodes__{node.Country}=http://node-{node.Country.ToLowerInvariant()}:8080");
            simulators.AppendLine($"Simulator__Integrations__{node.Country}={DevSecrets.ComposeIntegrationUrl("node", node.Country)}");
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

        // ADR-044: one Business host per country, serving both of its deployments; only they hold its key.
        foreach (var node in nodes)
        {
            var business = new StringBuilder()
                .AppendLine($"ASPNETCORE_ENVIRONMENT={urls.EnvironmentName}")
                .AppendLine($"Business__ApiKey={node.BusinessApiKey}")
                .AppendLine("Providers__SimulatorBaseUrl=http://simulators:8080/");
            // The worked adapter samples (synthetic national screening services): their credentials, as real ones would come from the Business Secret.
            static string DevCredential() => $"dev-{Convert.ToHexStringLower(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16))}";
            switch (node.Country)
            {
                case "JO":
                    business.AppendLine($"Business__Screening__ApiKey={DevCredential()}");
                    break;
                case "JM":
                    business.AppendLine($"Business__Screening__Token={DevCredential()}");
                    break;
                case "TT":
                    business.AppendLine("Business__Screening__ClientId=vnti-tt-node").AppendLine($"Business__Screening__ClientSecret={DevCredential()}");
                    break;
            }

            File.WriteAllText(Path.Combine(set.Directory, $"business-{node.Country.ToLowerInvariant()}.env"), business.ToString());
        }
        File.WriteAllText(Path.Combine(set.Directory, "postgres-password"), postgresPassword);
        File.WriteAllText(Path.Combine(set.Directory, "postgres.env"), $"POSTGRES_USER=vnti\nPOSTGRES_PASSWORD={postgresPassword}\nPOSTGRES_DB=vnti_home_{countries[0].ToLowerInvariant()}\n");
        File.WriteAllText(Path.Combine(set.Directory, "migrator.env"), $"VNTI_POSTGRES_HOST=postgres\nVNTI_POSTGRES_PASSWORD={postgresPassword}\nVNTI_COUNTRIES={string.Join(',', nodes.Select(n => n.Country))}\n");

        var notes = new StringBuilder()
            .AppendLine("VNTI local stack: development sign-ins (synthetic, local only, regenerate any time).")
            .AppendLine();
        foreach (var node in nodes)
        {
            var lower = node.Country.ToLowerInvariant();
            var home = set.Home(node.Country);
            notes.AppendLine($"Node {node.Country} citizen profile reviewers (government portal, Citizen profiles): reviewer@{lower}.vnti.test and reviewer2@{lower}.vnti.test / {node.SupervisorPassword}")
                .AppendLine($"Node {node.Country} citizen profile administrators (government portal, Citizen profiles: trust store): profiles-admin@{lower}.vnti.test and profiles-admin2@{lower}.vnti.test / {node.SupervisorPassword}")
                .AppendLine($"Home {node.Country} platform accounts (home API only, not used by the portals since ADR-052): reviewer@home-{lower}.vnti.test, admin@home-{lower}.vnti.test / {home.ReviewerPassword}")
                .AppendLine($"Home {node.Country} traveller portal: {urls.Portal(node.Country)}");
            notes.AppendLine($"Node {node.Country} supervisors (government portal): supervisor@{lower}.vnti.test and supervisor2@{lower}.vnti.test / {node.SupervisorPassword}")
                .AppendLine($"Node {node.Country} officer (government portal):    officer@{lower}.vnti.test / {node.OfficerPassword}")
                .AppendLine($"Node {node.Country} country administrators (government portal: users, products, integration clients): admin@{lower}.vnti.test and admin2@{lower}.vnti.test / {node.SupervisorPassword}");
        }

        notes.AppendLine().AppendLine("Travellers register themselves in their own country's traveller portal (a non-member national: the member country they visited last); verification codes appear in the simulator mailbox ({urls.Simulator}/mailbox).");
        File.WriteAllText(Path.Combine(set.Directory, "credentials.txt"), notes.ToString());
    }
}
