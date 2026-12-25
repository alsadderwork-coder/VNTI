using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Vnti.Admin.DevSetup;
using Vnti.Api.Integration;
using Vnti.Api.Main;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Enums;
using Vnti.Simulation.Api;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// The whole pilot in one process (ADR-031, no central hub): a traveller home service and a National Node for each of
/// JM and TT, and the simulators, each with its own databases and keys from the dev secrets tool. Each deployment runs
/// as its two processes (ADR-044): Main ("home-jm", "node-jm") and Integration ("home-jm-integration",
/// "node-jm-integration"), sharing the deployment's databases and keys. Cross-host HTTP goes through the test servers
/// by host name, so federation, payments webhooks and verification run over real HTTP.
/// </summary>
public sealed class PilotStack : IAsyncDisposable
{
    public const string Password = "Synthetic-pilot-password-1";

    /// <summary>Names the address a test call comes from; without it every call comes from this computer.</summary>
    public const string TestAddressHeader = "X-Test-Remote-Address";

    /// <summary>The JM traveller portal page the nodes send the browser to for wallet sign-in (not served in tests; the test plays the portal).</summary>
    public const string PortalSignInUrl = "http://portal.test/wallet/authorize";

    /// <summary>Nationality codes of the two synthetic members (ADR-031 nationality rule).</summary>
    public static readonly IReadOnlyDictionary<string, string> Nationalities = new Dictionary<string, string> { ["JM"] = "JAM", ["TT"] = "TTO" };

    /// <summary>Each member's traveller home service, by country.</summary>
    public required IReadOnlyDictionary<string, WebApplicationFactory<MainApiEntryPoint>> Homes { get; init; }

    /// <summary>The JM home service, where most tests register their (non-member national) travellers.</summary>
    public WebApplicationFactory<MainApiEntryPoint> Home => Homes["JM"];
    public required IReadOnlyDictionary<string, WebApplicationFactory<MainApiEntryPoint>> Nodes { get; init; }

    /// <summary>The Integration process of each home service (ADR-044), by country.</summary>
    public required IReadOnlyDictionary<string, WebApplicationFactory<IntegrationApiEntryPoint>> HomeIntegrations { get; init; }

    /// <summary>The Integration process of each node (ADR-044), by country.</summary>
    public required IReadOnlyDictionary<string, WebApplicationFactory<IntegrationApiEntryPoint>> NodeIntegrations { get; init; }
    public required WebApplicationFactory<SimulatorsEntryPoint> Simulators { get; init; }
    public required DevSecretSet Secrets { get; init; }

    private Dictionary<string, Func<HttpMessageHandler>> Router { get; init; } = [];

    /// <summary>ADR-073: the operator merchant at the simulated provider, and the secret its events are signed with.</summary>
    public const string OperatorMerchant = "operator";
    public const string OperatorProviderSecret = "synthetic-operator-provider-secret";

    /// <summary>ADR-073: the operator service, when the stack runs with operator collection.</summary>
    public WebApplicationFactory<Vnti.Api.Operator.OperatorApiEntryPoint>? Operator { get; init; }

    /// <summary>The Business hosts of JM and TT (ADR-044).</summary>
    private IReadOnlyList<IAsyncDisposable> BusinessHosts { get; init; } = [];

    /// <summary>A client that reaches every test server by its host name, as a phone reaches the home service and the nodes; redirects are not followed.</summary>
    public HttpClient RoutedClient() => new(new HostRouter(Router));

    /// <summary>The country's development credential CA (ADR-027), as a wallet or verifier pins it.</summary>
    public IReadOnlyList<System.Security.Cryptography.X509Certificates.X509Certificate2> CredentialRoots(string country) =>
        Vnti.Contracts.Credentials.X509Trust.ReadPem(File.ReadAllText(Path.Combine(Secrets.Directory, $"{country}-credential-ca.crt")));

    /// <summary>Connection strings of the node databases, for tests that age data to make timed work due.</summary>
    public required IReadOnlyDictionary<string, string> NodeDatabases { get; init; }

    /// <summary>The JM home service's vault database.</summary>
    public string VaultDatabase => VaultDatabases["JM"];

    public required IReadOnlyDictionary<string, string> VaultDatabases { get; init; }

    /// <param name="configureNode">Extra settings per node, for example its programme (ADR-028).</param>
    /// <param name="faceApi">ADR-075: a stand-in for the countries' Regula Face API.</param>
    /// <param name="configureHome">Extra settings per home service, for example sealed answers (ADR-037).</param>
    /// <param name="configureSimulators">Extra simulator settings, for example the civil register (ADR-050).</param>
    /// <param name="operatorCollection">ADR-073: runs the operator service, and every node collects through it.</param>
    public static async Task<PilotStack> StartAsync(PostgresFixture postgres, Action<string, IWebHostBuilder>? configureNode = null, Action<string, IWebHostBuilder>? configureHome = null, Action<IWebHostBuilder>? configureSimulators = null, bool operatorCollection = false, Func<HttpMessageHandler>? faceApi = null)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var homeDbs = new Dictionary<string, string>();
        var vaultDbs = new Dictionary<string, string>();
        var nodeDbs = new Dictionary<string, string>();
        foreach (var country in new[] { "JM", "TT" })
        {
            var lower = country.ToLowerInvariant();
            homeDbs[country] = await postgres.CreateAndMigrateAsync($"e2e_home_{lower}_{suffix}", StoreKind.Home, null);
            vaultDbs[country] = await postgres.CreateAndMigrateAsync($"e2e_vault_{lower}_{suffix}", StoreKind.Vault, null);
            nodeDbs[country] = await postgres.CreateAndMigrateAsync($"e2e_node_{lower}_{suffix}", StoreKind.Node, CountryCode.Parse(country));
        }

        var directory = Path.Combine(Path.GetTempPath(), $"vnti-e2e-{suffix}");
        var secrets = DevSecrets.Generate(directory, ["JM", "TT"], nodeBaseUrl: c => $"http://node-{c.ToLowerInvariant()}", homeBaseUrl: c => $"http://home-{c.ToLowerInvariant()}");
        var router = new Dictionary<string, Func<HttpMessageHandler>>(StringComparer.OrdinalIgnoreCase);

        // ADR-073: the operator service's database and the key that signs the shared content (home services pin its public half).
        var operatorDb = operatorCollection ? await postgres.CreateAndMigrateAsync($"e2e_operator_{suffix}", StoreKind.Operator, null) : null;
        var contentKeyPath = Path.Combine(directory, "operator-content.pem");
        var contentPublicPath = Path.Combine(directory, "operator-content-public.pem");
        if (operatorCollection)
        {
            using var contentKey = System.Security.Cryptography.ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256);
            await File.WriteAllTextAsync(contentKeyPath, contentKey.ExportPkcs8PrivateKeyPem());
            await File.WriteAllTextAsync(contentPublicPath, contentKey.ExportSubjectPublicKeyInfoPem());
        }

        void Common(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("Security:PasswordIterations", "1000");
            builder.UseSetting("Security:SignInPerMinute", "1000");
            builder.UseSetting("Federation:RelayPollMilliseconds", "100");
            builder.UseSetting("Jobs:Enabled", "false");
            builder.UseSetting("Federation:TrustBundlePath", secrets.TrustBundlePath);
            builder.UseSetting("Kafka:Enabled", "false");
            builder.UseSetting("Providers:SimulatorBaseUrl", "http://simulators/");
            // The screening adapter samples (JM token, TT client id and secret); the simulators check only that one is sent.
            builder.UseSetting("Business:Screening:Token", "test-token");
            builder.UseSetting("Business:Screening:ClientId", "test-client");
            builder.UseSetting("Business:Screening:ClientSecret", "test-secret");
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<IStartupFilter, RemoteAddressFilter>().ConfigureHttpClientDefaults(http => http.ConfigurePrimaryHttpMessageHandler(() => new HostRouter(router)));

                // The PKD client sets its own primary handler (no redirects), which replaces the defaults above (ADR-057).
                services.AddHttpClient(Vnti.Infra.Services.Trust.SvcPkdSync.ClientName).ConfigurePrimaryHttpMessageHandler(() => new HostRouter(router));
            });
        }

        var homes = new Dictionary<string, WebApplicationFactory<MainApiEntryPoint>>();
        var homeIntegrations = new Dictionary<string, WebApplicationFactory<IntegrationApiEntryPoint>>();
        foreach (var home in secrets.Homes)
        {
            var lower = home.Country.ToLowerInvariant();
            void ConfigureHome(IWebHostBuilder builder)
            {
                Common(builder);
                builder.UseSetting("Deployment:Role", "Home");
                builder.UseSetting("Business:Address", $"http://business-{lower}");
                builder.UseSetting("Deployment:Issuer", $"https://home-{lower}.vnti.test");
                builder.UseSetting("Deployment:Audience", $"vnti-home-{lower}");
                builder.UseSetting("Deployment:CountryCode", home.Country);
                builder.UseSetting("Home:NationalityCode", Nationalities[home.Country]);
                // ADR-052: the country's staff sign in at its node; the home service accepts their tokens.
                builder.UseSetting("Home:CountryStaff:Issuer", $"https://node-{lower}.vnti.test");
                builder.UseSetting("Home:CountryStaff:Audience", $"vnti-node-{lower}");
                builder.UseSetting("Home:CountryStaff:JwksUrl", $"http://node-{lower}/.well-known/jwks.json");
                builder.UseSetting("Programme:PhysicalCard:Enabled", "true");
                builder.UseSetting("PhoneWallet:SimulatorUrl", "http://simulators/");
                builder.UseSetting("ConnectionStrings:Home", homeDbs[home.Country]);
                builder.UseSetting("ConnectionStrings:Vault", vaultDbs[home.Country]);
                builder.UseSetting("Tokens:SigningKeyPemPath", home.TokenKeyPath);
                builder.UseSetting("Federation:SigningKeyPemPath", home.FederationKeyPath);
                builder.UseSetting("Federation:Peers:node-JM", "http://node-jm-integration");
                builder.UseSetting("Federation:Peers:node-TT", "http://node-tt-integration");
                builder.UseSetting("Wallet:CredentialIssuers:JM", "http://node-jm");
                builder.UseSetting("Wallet:CredentialIssuers:TT", "http://node-tt");
                builder.UseSetting("Crypto:Vault:KeyId", home.FieldKeyId);
                builder.UseSetting("Crypto:Vault:FieldKey", home.FieldKey);
                builder.UseSetting("Crypto:Vault:LookupKey", home.LookupKey);
                builder.UseSetting("Seed:Accounts:0:Email", "reviewer@platform.vnti.test");
                builder.UseSetting("Seed:Accounts:0:Password", Password);
                builder.UseSetting("Seed:Accounts:0:Role", "platform-reviewer");
                builder.UseSetting("Seed:Accounts:0:DisplayName", "Reviewer");
                builder.UseSetting("Seed:Accounts:1:Email", "reviewer2@platform.vnti.test");
                builder.UseSetting("Seed:Accounts:1:Password", Password);
                builder.UseSetting("Seed:Accounts:1:Role", "platform-reviewer");
                builder.UseSetting("Seed:Accounts:1:DisplayName", "Second reviewer");
                builder.UseSetting("Seed:Accounts:2:Email", "admin@platform.vnti.test");
                builder.UseSetting("Seed:Accounts:2:Password", Password);
                builder.UseSetting("Seed:Accounts:2:Role", "platform-admin");
                builder.UseSetting("Seed:Accounts:2:DisplayName", "Platform administrator");
                builder.UseSetting("Seed:Accounts:3:Email", "admin2@platform.vnti.test");
                builder.UseSetting("Seed:Accounts:3:Password", Password);
                builder.UseSetting("Seed:Accounts:3:Role", "platform-admin");
                builder.UseSetting("Seed:Accounts:3:DisplayName", "Second platform administrator");
                builder.UseSetting("Seed:TrustMaterialFromSimulator", "true");
                builder.UseSetting("WalletProvider:Issuer", $"http://home-{lower}");
                builder.UseSetting("WalletProvider:SigningKeyPemPath", home.WalletProviderKeyPath);
                builder.UseSetting("WalletProvider:CertificateChainPemPath", home.WalletProviderChainPath);
                builder.UseSetting("WalletProvider:AndroidRootsPemPath", secrets.Android.RootsPath);
                builder.UseSetting("WalletProvider:AllowSoftwareKeys", "true");
                if (operatorCollection)
                {
                    builder.UseSetting("Operator:BaseUrl", "http://operator-api");
                    builder.UseSetting("Operator:ContentKeyPath", contentPublicPath);
                }

                configureHome?.Invoke(home.Country, builder);
            }

            homes[home.Country] = new Configured<MainApiEntryPoint>(ConfigureHome);
            homeIntegrations[home.Country] = new Configured<IntegrationApiEntryPoint>(ConfigureHome);
        }

        var nodes = new Dictionary<string, WebApplicationFactory<MainApiEntryPoint>>();
        var nodeIntegrations = new Dictionary<string, WebApplicationFactory<IntegrationApiEntryPoint>>();
        foreach (var node in secrets.Nodes)
        {
            var lower = node.Country.ToLowerInvariant();
            void ConfigureNode(IWebHostBuilder builder)
            {
                Common(builder);
                builder.UseSetting("Deployment:Role", "Node");
                builder.UseSetting("Business:Address", $"http://business-{lower}");
                builder.UseSetting("Deployment:Issuer", $"https://node-{lower}.vnti.test");
                builder.UseSetting("Deployment:Audience", $"vnti-node-{lower}");
                builder.UseSetting("Deployment:CountryCode", node.Country);
                builder.UseSetting("ConnectionStrings:Node", nodeDbs[node.Country]);
                builder.UseSetting("Node:PublicBaseUrl", $"http://node-{lower}");
                builder.UseSetting("Node:IntegrationBaseUrl", $"http://node-{lower}-integration");
                builder.UseSetting("Tokens:SigningKeyPemPath", node.TokenKeyPath);
                builder.UseSetting("Credentials:SigningKeyPemPath", node.CredentialKeyPath);
                builder.UseSetting("Credentials:EcSigningKeyPemPath", node.CredentialEcKeyPath);
                builder.UseSetting("Credentials:CertificateChainPemPath", node.CredentialChainPath);
                builder.UseSetting("Federation:SigningKeyPemPath", node.FederationKeyPath);
                builder.UseSetting("Federation:AnswerKeyPemPath", node.AnswerKeyPath);
                builder.UseSetting("Federation:Peers:home-JM", "http://home-jm-integration");
                builder.UseSetting("Federation:Peers:home-TT", "http://home-tt-integration");
                // ADR-047: the other node, for grant tokens, and the credentials the two countries gave each other.
                var other = node.Country == "JM" ? "TT" : "JM";
                builder.UseSetting($"Federation:Peers:node-{other}", $"http://node-{other.ToLowerInvariant()}-integration");
                builder.UseSetting("Seed:CountryGrantsPath", node.CountryGrantsPath);
                // ADR-028, ADR-033 R3 and R5: the demo programme and the synthetic legal-basis register.
                foreach (var (key, value) in DemoCountries.ProgrammeSettings(node.Country, Nationalities.Keys).Concat(DemoCountries.LegalBasisSettings(node.Country, Nationalities.Keys)))
                {
                    builder.UseSetting(key, value);
                }

                builder.UseSetting("Crypto:Node:KeyId", node.FieldKeyId);
                builder.UseSetting("Crypto:Node:FieldKey", node.FieldKey);
                builder.UseSetting("Crypto:Node:LookupKey", node.LookupKey);
                builder.UseSetting("Payments:WebhookSecret", node.WebhookSecret);
                builder.UseSetting("Payments:PlatformFeeSchedulePath", secrets.PlatformFees.GetValueOrDefault(node.Country, string.Empty));
                builder.UseSetting("Seed:SampleProducts", "true");
                builder.UseSetting("Wallet:MinimumKeyStorage", "software");
                builder.UseSetting("Wallet:HomeSignInUrls:JM", PortalSignInUrl);
                builder.UseSetting("Wallet:HomeSignInUrls:TT", "http://portal-tt.test/wallet/authorize");
                if (node.Country == "TT")
                {
                    // FR-AUD-011: TT's (synthetic) law withholds border-authority checks from the traveller's log.
                    builder.UseSetting("Disclosure:Withhold:border", "TT synthetic border security exemption (test only)");
                }

                builder.UseSetting("Seed:Accounts:0:Email", $"supervisor@{lower}.vnti.test");
                builder.UseSetting("Seed:Accounts:0:Password", Password);
                builder.UseSetting("Seed:Accounts:0:Role", "supervisor");
                builder.UseSetting("Seed:Accounts:0:DisplayName", "Supervisor");
                builder.UseSetting("Seed:Accounts:1:Email", $"officer@{lower}.vnti.test");
                builder.UseSetting("Seed:Accounts:1:Password", Password);
                builder.UseSetting("Seed:Accounts:1:Role", "officer");
                builder.UseSetting("Seed:Accounts:1:DisplayName", "Officer");
                builder.UseSetting("Seed:Accounts:2:Email", $"supervisor2@{lower}.vnti.test");
                builder.UseSetting("Seed:Accounts:2:Password", Password);
                builder.UseSetting("Seed:Accounts:2:Role", "supervisor");
                builder.UseSetting("Seed:Accounts:2:DisplayName", "Second supervisor");
                builder.UseSetting("Seed:Accounts:3:Email", $"admin@{lower}.vnti.test");
                builder.UseSetting("Seed:Accounts:3:Password", Password);
                builder.UseSetting("Seed:Accounts:3:Role", "country-admin");
                builder.UseSetting("Seed:Accounts:3:DisplayName", "Country administrator");
                var index = 0;
                foreach (var verifier in secrets.Verifiers.Where(v => v.Country == node.Country))
                {
                    builder.UseSetting($"Seed:Verifiers:{index}:ClientId", verifier.ClientId);
                    builder.UseSetting($"Seed:Verifiers:{index}:Name", verifier.Name);
                    builder.UseSetting($"Seed:Verifiers:{index}:ClaimSet", verifier.ClaimSet);
                    builder.UseSetting($"Seed:Verifiers:{index}:PublicJwkPath", verifier.PublicJwkPath);
                    index++;
                }

                if (operatorCollection)
                {
                    builder.UseSetting("Payments:Collection", "operator");
                    builder.UseSetting("Payments:OperatorBaseUrl", "http://operator-api");
                }

                configureNode?.Invoke(node.Country, builder);
            }

            nodes[node.Country] = new Configured<MainApiEntryPoint>(ConfigureNode);
            nodeIntegrations[node.Country] = new Configured<IntegrationApiEntryPoint>(ConfigureNode);
        }

        // Each country's Business host (ADR-044): the only process that calls the (simulated) outside systems.
        var jamaica = BusinessHost<Vnti.Business.Jamaica.JamaicaIntegrations>(router, faceApi is not null);
        var trinidad = BusinessHost<Vnti.Business.TrinidadAndTobago.TrinidadAndTobagoIntegrations>(router, faceApi is not null);

        var simulators = new Configured<SimulatorsEntryPoint>(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("Simulator:PublicBaseUrl", "http://simulators");
            foreach (var node in secrets.Nodes)
            {
                builder.UseSetting($"Simulator:Homes:{node.Country}", $"http://home-{node.Country.ToLowerInvariant()}");
                builder.UseSetting($"Simulator:WebhookSecrets:{node.Country}", node.WebhookSecret);
                builder.UseSetting($"Simulator:Nodes:{node.Country}", $"http://node-{node.Country.ToLowerInvariant()}");
                builder.UseSetting($"Simulator:Integrations:{node.Country}", $"http://node-{node.Country.ToLowerInvariant()}-integration");
            }

            var index = 0;
            foreach (var verifier in secrets.Verifiers)
            {
                builder.UseSetting($"Simulator:Verifiers:{index}:ClientId", verifier.ClientId);
                builder.UseSetting($"Simulator:Verifiers:{index}:Country", verifier.Country);
                builder.UseSetting($"Simulator:Verifiers:{index}:ClaimSet", verifier.ClaimSet);
                builder.UseSetting($"Simulator:Verifiers:{index}:Name", verifier.Name);
                builder.UseSetting($"Simulator:Verifiers:{index}:KeyPath", verifier.PrivateKeyPath);
                index++;
            }

            builder.UseSetting($"Simulator:WebhookSecrets:{OperatorMerchant}", OperatorProviderSecret);
            configureSimulators?.Invoke(builder);
            builder.ConfigureTestServices(services => services.ConfigureHttpClientDefaults(http => http.ConfigurePrimaryHttpMessageHandler(() => new HostRouter(router))));
        });

        Configured<Vnti.Api.Operator.OperatorApiEntryPoint>? operatorHost = null;
        if (operatorDb is not null)
        {
            operatorHost = new Configured<Vnti.Api.Operator.OperatorApiEntryPoint>(builder =>
            {
                builder.UseEnvironment("Testing");
                builder.UseSetting("ConnectionStrings:Operator", operatorDb);
                builder.UseSetting("Security:PasswordIterations", "1000");
                builder.UseSetting("Security:SignInPerMinute", "1000");
                builder.UseSetting("Operator:PublicBaseUrl", "http://operator-api");
                builder.UseSetting("Operator:ProviderBaseUrl", "http://simulators");
                builder.UseSetting("Operator:Merchant", OperatorMerchant);
                builder.UseSetting("Operator:ProviderWebhookSecret", OperatorProviderSecret);
                builder.UseSetting("Operator:ContentKeyPath", contentKeyPath);
                // Tests forward the provider's events themselves (OperatorEventForwarder.ForwardPendingAsync).
                builder.UseSetting("Operator:ForwardEvents", "false");
                foreach (var node in secrets.Nodes)
                {
                    builder.UseSetting($"Operator:Countries:{node.Country}:Secret", node.WebhookSecret);
                    builder.UseSetting($"Operator:Countries:{node.Country}:Name", node.Country);
                }

                string[][] staff = [["admin@operator.vnti.test", "operator-admin"], ["content@operator.vnti.test", "operator-content"]];
                for (var i = 0; i < staff.Length; i++)
                {
                    builder.UseSetting($"Operator:Accounts:{i}:Email", staff[i][0]);
                    builder.UseSetting($"Operator:Accounts:{i}:Password", Password);
                    builder.UseSetting($"Operator:Accounts:{i}:Role", staff[i][1]);
                }

                builder.ConfigureTestServices(services => services.ConfigureHttpClientDefaults(http => http.ConfigurePrimaryHttpMessageHandler(() => new HostRouter(router))));
            });
            router["operator-api"] = () => operatorHost.Server.CreateHandler();
        }

        if (faceApi is not null)
        {
            router["face-api"] = faceApi;
        }

        router["simulators"] = () => simulators.Server.CreateHandler();
        router["business-jm"] = () => jamaica.Server.CreateHandler();
        router["business-tt"] = () => trinidad.Server.CreateHandler();

        foreach (var (country, factory) in homes)
        {
            router[$"home-{country.ToLowerInvariant()}"] = () => factory.Server.CreateHandler();
        }

        foreach (var (country, factory) in nodes)
        {
            router[$"node-{country.ToLowerInvariant()}"] = () => factory.Server.CreateHandler();
        }

        foreach (var (country, factory) in homeIntegrations)
        {
            router[$"home-{country.ToLowerInvariant()}-integration"] = () => factory.Server.CreateHandler();
        }

        foreach (var (country, factory) in nodeIntegrations)
        {
            router[$"node-{country.ToLowerInvariant()}-integration"] = () => factory.Server.CreateHandler();
        }

        // Start in dependency order: simulators, home services (nodes publish to them), nodes; Integration before Main.
        _ = simulators.Server;
        _ = operatorHost?.Server;
        foreach (var country in homes.Keys)
        {
            _ = homeIntegrations[country].Server;
            _ = homes[country].Server;
        }

        foreach (var country in nodes.Keys)
        {
            _ = nodeIntegrations[country].Server;
            _ = nodes[country].Server;
        }

        return new PilotStack { Operator = operatorHost, BusinessHosts = [jamaica, trinidad], Router = router, Homes = homes, Nodes = nodes, HomeIntegrations = homeIntegrations, NodeIntegrations = nodeIntegrations, Simulators = simulators, Secrets = secrets, NodeDatabases = nodeDbs, VaultDatabases = vaultDbs };
    }

    /// <summary>"home-jm" / "home-tt" for a home service ("home" is the JM one), "simulators", or a node by country code.</summary>
    public HttpClient Client(string host) => host switch
    {
        "home" or "home-jm" => Homes["JM"].CreateClient(),
        "home-tt" => Homes["TT"].CreateClient(),
        "simulators" => Simulators.CreateClient(),
        "operator" => Operator!.CreateClient(),
        _ => Nodes[host].CreateClient(),
    };

    /// <summary>A node's settings in both of its processes (ADR-044), for tests that change configuration in memory.</summary>
    public IEnumerable<Vnti.Infra.Settings.NodeSettings> NodeSettings(string country) =>
        [Nodes[country].Services.GetRequiredService<Vnti.Infra.Settings.NodeSettings>(), NodeIntegrations[country].Services.GetRequiredService<Vnti.Infra.Settings.NodeSettings>()];

    /// <summary>The Integration process (ADR-044) of "home-jm" / "home-tt" or of a node by country code.</summary>
    public HttpClient IntegrationClient(string host) => host switch
    {
        "home" or "home-jm" => HomeIntegrations["JM"].CreateClient(),
        "home-tt" => HomeIntegrations["TT"].CreateClient(),
        _ => NodeIntegrations[host].CreateClient(),
    };

    public static void UseToken(HttpClient client, string token) => client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

    public static async Task<string> SignInAsync(HttpClient client, string path, string email, string password)
    {
        using var response = await client.PostAsJsonAsync(path, new { email, password });
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return body.GetProperty("accessToken").GetString()!;
    }

    public static async Task<T> WaitForAsync<T>(Func<Task<T>> probe, Func<T, bool> done, string what, int seconds = 30)
    {
        var until = DateTime.UtcNow.AddSeconds(seconds);
        T last;
        do
        {
            last = await probe();
            if (done(last))
            {
                return last;
            }

            await Task.Delay(150);
        }
        while (DateTime.UtcNow < until);

        throw new TimeoutException($"Timed out waiting for {what}. Last value: {JsonSerializer.Serialize(last)}");
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var home in Homes.Values)
        {
            await home.DisposeAsync();
        }

        foreach (var node in Nodes.Values)
        {
            await node.DisposeAsync();
        }

        foreach (var integration in HomeIntegrations.Values.Concat(NodeIntegrations.Values))
        {
            await integration.DisposeAsync();
        }

        foreach (var business in BusinessHosts)
        {
            await business.DisposeAsync();
        }

        await Simulators.DisposeAsync();
        if (Operator is not null)
        {
            await Operator.DisposeAsync();
        }

        try
        {
            Directory.Delete(Secrets.Directory, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private static Configured<T> BusinessHost<T>(Dictionary<string, Func<HttpMessageHandler>> router, bool faceApi)
        where T : class => new(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("Providers:SimulatorBaseUrl", "http://simulators/");
            // The screening adapter samples (JM token, TT client id and secret); the simulators check only that one is sent.
            builder.UseSetting("Business:Screening:Token", "test-token");
            builder.UseSetting("Business:Screening:ClientId", "test-client");
            builder.UseSetting("Business:Screening:ClientSecret", "test-secret");
            if (faceApi)
            {
                builder.UseSetting("Business:RegulaFace:BaseUrl", "http://face-api");
            }

            builder.ConfigureTestServices(services => services.ConfigureHttpClientDefaults(http => http.ConfigurePrimaryHttpMessageHandler(() => new HostRouter(router))));
        });

    /// <summary>The in-memory test server has no client address, but grants are checked against one (ADR-047).</summary>
    private sealed class RemoteAddressFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (context, inner) =>
            {
                context.Connection.RemoteIpAddress = context.Request.Headers[TestAddressHeader] is { Count: 1 } value ? IPAddress.Parse(value!) : context.Connection.RemoteIpAddress ?? IPAddress.Loopback;
                await inner(context);
            });
            next(app);
        };
    }

    private sealed class Configured<T>(Action<IWebHostBuilder> configure) : WebApplicationFactory<T>
        where T : class
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder) => configure(builder);
    }

    /// <summary>Routes a request to the test server named by its host ("home-jm", "node-jm", "simulators").</summary>
    private sealed class HostRouter(Dictionary<string, Func<HttpMessageHandler>> routes) : DelegatingHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var host = request.RequestUri!.Host;
            if (!routes.TryGetValue(host, out var handler))
            {
                throw new HttpRequestException($"No test server for host '{host}'.");
            }

            using var invoker = new HttpMessageInvoker(handler(), disposeHandler: true);
            return await invoker.SendAsync(request, cancellationToken);
        }
    }
}
