using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.IdentityModel.Tokens;
using Vnti.Admin.DevSetup;
using Vnti.Contracts.Federation;
using Vnti.Core.Services.Messaging;
using Vnti.Infra.Security;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// ADR-047 end to end: JM grants TT access. A message from TT needs a token bought with the client id, secret and a
/// one-time code, an address in the grant's networks and the permission for its type, at JM's node and at JM's traveller
/// service alike. A change takes effect at once and needs somebody else's approval. Synthetic data only.
/// </summary>
public sealed class CountryGrantTests(PostgresFixture postgres)
{
    private const string Here = "127.0.0.1";
    private const string Elsewhere = "203.0.113.9";
    private static readonly string[] Networks = [Here];
    private static readonly string[] OtherNetworks = ["198.51.100.0/24"];
    private static readonly string[] StaffPermission = ["applications.read"];

    private static EnvelopeSigner Signer(string deployment, string keyPath)
    {
        var rsa = RSA.Create();
        rsa.ImportFromPem(File.ReadAllText(keyPath));
        var jwk = JsonWebKeyConverter.ConvertFromRSASecurityKey(new RsaSecurityKey(rsa.ExportParameters(false)));
        return new EnvelopeSigner(deployment, new SigningCredentials(new RsaSecurityKey(rsa) { KeyId = Base64UrlEncoder.Encode(jwk.ComputeJwkThumbprint()) }, SecurityAlgorithms.RsaSha256), TimeProvider.System);
    }

    /// <summary>
    /// Sends a message that the receiving deployment has no handler for: 422 means it passed the grant check, and nothing is
    /// stored. 401 and 403 are refusals of the grant check.
    /// </summary>
    private static async Task<(HttpStatusCode Status, string Detail)> SendAsync(HttpClient to, EnvelopeSigner from, string recipient, string messageType, string? token, string address, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/federation/v1/messages")
        {
            Content = new StringContent(from.Sign(recipient, new FederationMessage(messageType, "test", "grant-test", JsonSerializer.SerializeToElement(new { })))),
        };
        request.Headers.Add(PilotStack.TestAddressHeader, address);
        if (token is not null)
        {
            request.Headers.Add("X-VNTI-Grant", token);
        }

        using var response = await to.SendAsync(request, ct);
        return (response.StatusCode, await response.Content.ReadAsStringAsync(ct));
    }

    private static async Task<HttpResponseMessage> TokenAsync(HttpClient node, string clientId, string secret, string code, string address, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/integration/v1/token")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string> { ["grant_type"] = "client_credentials", ["client_id"] = clientId, ["client_secret"] = secret, ["totp"] = code }),
        };
        request.Headers.Add(PilotStack.TestAddressHeader, address);
        return await node.SendAsync(request, ct);
    }

    private static async Task<JsonElement> OkAsync(Task<HttpResponseMessage> call, CancellationToken ct)
    {
        using var response = await call;
        var body = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.IsSuccessStatusCode, body);
        return body.Length == 0 ? default : JsonSerializer.Deserialize<JsonElement>(body);
    }

    [Fact]
    public async Task A_country_sends_only_what_it_was_granted_from_where_it_was_granted()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        const string clients = "/api/countries/JM/integration-clients";
        var jmNode = stack.IntegrationClient("JM");
        var jmHome = stack.IntegrationClient("home-jm");
        var ttNode = stack.IntegrationClient("TT");
        var ttNodeSigner = Signer("node:TT", stack.Secrets.Nodes.Single(n => n.Country == "TT").FederationKeyPath);
        var ttHomeSigner = Signer("home:TT", stack.Secrets.Home("TT").FederationKeyPath);
        var jmHomeSigner = Signer("home:JM", stack.Secrets.Home("JM").FederationKeyPath);
        var admin = await TravellerFlow.SignedInAsync(stack, "JM", "admin@jm.vnti.test");
        var ttAdmin = await TravellerFlow.SignedInAsync(stack, "TT", "admin@tt.vnti.test");

        // The demo grants work by themselves: TT's products reached JM's traveller service over a granted connection.
        var travellers = stack.Client("home-jm");
        await PilotStack.WaitForAsync(() => travellers.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "TT's products at JM's traveller service");

        // A second administrator, for the approvals.
        var supervisorId = (await admin.GetFromJsonAsync<JsonElement>("/api/countries/JM/users", ct)).EnumerateArray().First(u => u.GetProperty("email").GetString() == "supervisor@jm.vnti.test").GetProperty("id").GetGuid();
        await OkAsync(admin.PostAsJsonAsync($"/api/countries/JM/users/{supervisorId}/exceptions", new { permission = "integration-clients.manage", grant = true, reason = "Second administrator for the test" }, ct), ct);
        var second = await TravellerFlow.SignedInAsync(stack, "JM", "supervisor@jm.vnti.test");

        var grant = (await admin.GetFromJsonAsync<JsonElement>(clients, ct)).EnumerateArray().Single(c => c.GetProperty("memberCountry").GetString() == "TT");
        var id = grant.GetProperty("id").GetGuid();
        var clientId = grant.GetProperty("clientId").GetString()!;
        var permissions = grant.GetProperty("scopes").EnumerateArray().Select(p => p.GetString()!).ToList();
        Assert.Equal("Active", grant.GetProperty("status").GetString());

        // One grant per member; a country never gets staff permissions, nor an outside system a country's.
        var options = await admin.GetFromJsonAsync<JsonElement>($"{clients}/options", ct);
        Assert.Equal(0, options.GetProperty("members").GetArrayLength());
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync(clients, new { name = "Again", memberCountry = "TT", scopes = permissions, networks = Networks }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(clients, new { name = "Nobody", memberCountry = "FR", scopes = permissions, networks = Networks }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync($"{clients}/{id}", new { name = "TT", scopes = StaffPermission, networks = Networks }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(clients, new { name = "Carrier", scopes = permissions, networks = Networks }, ct)).StatusCode);

        // New secret and new TOTP key, each on its own. TT stores them; nothing of them can be read back.
        var secret = (await OkAsync(admin.PostAsync($"{clients}/{id}/rotate-secret", null, ct), ct)).GetProperty("secret").GetString()!;
        var key = (await OkAsync(admin.PostAsync($"{clients}/{id}/rotate-totp", null, ct), ct)).GetProperty("totpKey").GetString()!;
        Assert.Equal(HttpStatusCode.BadRequest, (await ttAdmin.PutAsJsonAsync("/api/countries/TT/partner-credentials/JM", new { clientId, clientSecret = secret, totpKey = "not a key" }, ct)).StatusCode);
        await OkAsync(ttAdmin.PutAsJsonAsync("/api/countries/TT/partner-credentials/JM", new { clientId, clientSecret = secret, totpKey = key }, ct), ct);
        var held = await ttAdmin.GetStringAsync("/api/countries/TT/partner-credentials", ct);
        Assert.Contains(clientId, held, StringComparison.Ordinal);
        Assert.DoesNotContain(secret, held, StringComparison.Ordinal);
        Assert.DoesNotContain(key, held, StringComparison.Ordinal);

        // TT's traveller service gets the token from its own node; nobody else does.
        async Task<HttpResponseMessage> PeerTokenAsync(EnvelopeSigner from) => await ttNode.PostAsync("/federation/v1/peer-token", new StringContent(from.Sign("node:TT", new FederationMessage(MessageTypes.PeerTokenRequest, MessagePurposes.CountryAccess, "JM", JsonSerializer.SerializeToElement(new { country = "JM" })))), ct);
        Assert.Equal(HttpStatusCode.Unauthorized, (await PeerTokenAsync(jmHomeSigner)).StatusCode);
        var answer = await PilotStack.WaitForAsync(async () => await OkAsync(PeerTokenAsync(ttHomeSigner), ct), a => a.GetProperty("token").ValueKind == JsonValueKind.String, "a token for TT's traveller service", 45);
        var token = answer.GetProperty("token").GetString()!;

        // The credential alone is not enough: the code must be right and unused, and the address listed.
        var next = Totp.CodeAt(key, Totp.StepAt(DateTimeOffset.UtcNow) + 1);
        Assert.Equal(HttpStatusCode.Unauthorized, (await TokenAsync(jmNode, clientId, secret, next, Elsewhere, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await TokenAsync(jmNode, clientId, "wrong", next, Here, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await TokenAsync(jmNode, clientId, secret, next == "000000" ? "000001" : "000000", Here, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await TokenAsync(jmNode, clientId, secret, "", Here, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await TokenAsync(jmNode, clientId, secret, next, Here, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await TokenAsync(jmNode, clientId, secret, next, Here, ct)).StatusCode);

        // Every message needs the token, from a listed address. A signature alone no longer does.
        Task<(HttpStatusCode Status, string Detail)> ToNode(string type, string? with, string address = Here) => SendAsync(jmNode, ttHomeSigner, "node:JM", type, with, address, ct);
        Task<(HttpStatusCode Status, string Detail)> ToHome(string type, string? with, string address = Here) => SendAsync(jmHome, ttNodeSigner, "home:JM", type, with, address, ct);
        Assert.Equal(HttpStatusCode.Unauthorized, (await ToNode(MessageTypes.StatusChanged, null)).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await ToHome(MessageTypes.Withdraw, null)).Status);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await ToNode(MessageTypes.StatusChanged, token)).Status);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await ToHome(MessageTypes.Withdraw, token)).Status);
        Assert.Contains("not in the grant's networks", (await ToNode(MessageTypes.StatusChanged, token, Elsewhere)).Detail, StringComparison.Ordinal);
        Assert.Contains("not in the grant's networks", (await ToHome(MessageTypes.Withdraw, token, Elsewhere)).Detail, StringComparison.Ordinal);

        // A type that stays inside one country is refused whatever the grant says: TT cannot rewrite JM's own grants.
        Assert.Equal(HttpStatusCode.Forbidden, (await ToHome(MessageTypes.CountryGrantChanged, token)).Status);

        // JM's own two deployments need no grant.
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await SendAsync(jmNode, jmHomeSigner, "node:JM", MessageTypes.StatusChanged, null, Elsewhere, ct)).Status);

        // A narrower grant stops at once, and counts again only when somebody else than its author approved it.
        var narrower = permissions.Where(p => p != "exchange.status" && p != "exchange.applications").ToList();
        await OkAsync(admin.PutAsJsonAsync($"{clients}/{id}", new { name = "TT", scopes = narrower, networks = Networks }, ct), ct);
        Assert.Contains("waiting for approval", (await ToNode(MessageTypes.FirstEntryRecorded, token)).Detail, StringComparison.Ordinal);
        Assert.False((await admin.PostAsync($"{clients}/{id}/approve", null, ct)).IsSuccessStatusCode);
        await OkAsync(second.PostAsync($"{clients}/{id}/approve", null, ct), ct);
        Assert.Contains("does not include exchange.status", (await ToNode(MessageTypes.StatusChanged, token)).Detail, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await ToNode(MessageTypes.DisclosureNotice, token)).Status);

        // JM's traveller service follows its node within moments, with the same rules.
        await PilotStack.WaitForAsync(async () => (await ToHome(MessageTypes.Withdraw, token)).Detail, d => d.Contains("does not include exchange.applications", StringComparison.Ordinal), "the narrower grant at JM's traveller service");

        // Somebody who changes a grant cannot approve it alone, whoever created it.
        await OkAsync(second.PutAsJsonAsync($"{clients}/{id}", new { name = "TT", scopes = permissions, networks = OtherNetworks }, ct), ct);
        Assert.False((await second.PostAsync($"{clients}/{id}/approve", null, ct)).IsSuccessStatusCode);
        await OkAsync(admin.PostAsync($"{clients}/{id}/approve", null, ct), ct);
        Assert.Equal(HttpStatusCode.Forbidden, (await ToNode(MessageTypes.StatusChanged, token)).Status);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await ToNode(MessageTypes.StatusChanged, token, "198.51.100.7")).Status);

        // Suspended: the token is still valid, the grant is not.
        await OkAsync(admin.PostAsJsonAsync($"{clients}/{id}/suspend", new { reason = "Synthetic incident" }, ct), ct);
        Assert.Contains("suspended", (await ToNode(MessageTypes.StatusChanged, token, "198.51.100.7")).Detail, StringComparison.Ordinal);
        await PilotStack.WaitForAsync(async () => (await ToHome(MessageTypes.Withdraw, token, "198.51.100.7")).Detail, d => d.Contains("suspended", StringComparison.Ordinal), "the suspension at JM's traveller service");

        // Every refusal is in JM's audit trail with the address and the reason.
        await using var connection = new Npgsql.NpgsqlConnection(stack.NodeDatabases["JM"]);
        await connection.OpenAsync(ct);
        await using var command = new Npgsql.NpgsqlCommand("SELECT string_agg(reason, E'\\n') FROM audit_event WHERE action = 'federation.grant.refused' AND actor_id = 'home:TT'", connection);
        var reasons = (string)(await command.ExecuteScalarAsync(ct))!;
        Assert.Contains($"no grant token (from {Here})", reasons, StringComparison.Ordinal);
        Assert.Contains($"(from {Elsewhere})", reasons, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_network_that_still_exchanges_its_credentials_can_run_on_signatures_alone()
    {
        static void Open(string country, Microsoft.AspNetCore.Hosting.IWebHostBuilder builder) => builder.UseSetting("Federation:RequireCountryGrants", "false").UseSetting("Seed:CountryGrantsPath", string.Empty);
        await using var stack = await PilotStack.StartAsync(postgres, Open, Open);
        var ct = TestContext.Current.CancellationToken;
        foreach (var country in new[] { "home-jm", "home-tt" })
        {
            var home = stack.Client(country);
            await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, $"both catalogues at {country}");
        }
    }
}
