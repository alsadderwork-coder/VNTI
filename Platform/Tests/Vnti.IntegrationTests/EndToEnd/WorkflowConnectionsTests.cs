using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// Officer portal plan item 26 (BRD-002): connections for HTTP steps are managed in the portal. One administrator
/// proposes, a different one applies; the secret is never returned; a deployment connection's name cannot be taken;
/// the host must be the connection's own and inside the deployment's allowed hosts. Synthetic data only.
/// </summary>
public sealed class WorkflowConnectionsTests(PostgresFixture postgres)
{
    private const string NewPassword = "synthetic-second-admin-password-7";

    [Fact]
    public async Task A_connection_needs_a_second_administrator_and_never_shows_its_secret()
    {
        await using var stack = await PilotStack.StartAsync(postgres, configureNode: (_, builder) =>
        {
            builder.UseSetting("Workflow:AllowedHosts:0", "simulators");
            builder.UseSetting("Workflow:Connections:national-register:BaseUrl", "http://simulators:8080/national/v1/TT/");
        });
        var ct = TestContext.Current.CancellationToken;
        var admin = await TravellerFlow.SignedInAsync(stack, "TT", "admin@tt.vnti.test");
        var second = await SecondAdminAsync(stack, admin, ct);
        const string secret = "synthetic-connection-secret-123";

        // The deployment's own connection is listed read-only and its name cannot be taken.
        var list = await admin.GetFromJsonAsync<JsonElement>("/api/countries/TT/workflow/connections/manage", ct);
        Assert.Contains(list.EnumerateArray(), c => c.GetProperty("name").GetString() == "national-register" && c.GetProperty("source").GetString() == "deployment");
        var taken = await admin.PutAsJsonAsync("/api/countries/TT/workflow/connections/national-register", Input("http://simulators:8080/x/", secret), ct);
        Assert.Equal(HttpStatusCode.Conflict, taken.StatusCode);

        // A host outside the deployment's allowed hosts is refused.
        var outside = await admin.PutAsJsonAsync("/api/countries/TT/workflow/connections/watchlist", Input("https://example.test/v1/", secret), ct);
        Assert.Equal(HttpStatusCode.BadRequest, outside.StatusCode);

        var proposed = await (await admin.PutAsJsonAsync("/api/countries/TT/workflow/connections/watchlist", Input("http://simulators:8080/national/v1/TT/", secret), ct)).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.True(proposed.GetProperty("secretChanged").GetBoolean());
        var raw = await admin.GetStringAsync("/api/countries/TT/workflow/connections/manage", ct);
        Assert.DoesNotContain(secret, raw, StringComparison.Ordinal);

        // Not in force before approval; the proposer cannot approve.
        var designer = await admin.GetFromJsonAsync<JsonElement>("/api/countries/TT/workflow/connections", ct);
        Assert.DoesNotContain(designer.EnumerateArray(), c => c.GetProperty("name").GetString() == "watchlist");
        var id = proposed.GetProperty("id").GetGuid();
        var self = await admin.PostAsJsonAsync($"/api/countries/TT/workflow/connection-changes/{id}/decision", new { approve = true }, ct);
        Assert.Equal(HttpStatusCode.Forbidden, self.StatusCode);
        (await second.PostAsJsonAsync($"/api/countries/TT/workflow/connection-changes/{id}/decision", new { approve = true, note = "Checked." }, ct)).EnsureSuccessStatusCode();

        var live = await PilotStack.WaitForAsync(() => admin.GetFromJsonAsync<JsonElement>("/api/countries/TT/workflow/connections", ct),
            c => c.EnumerateArray().Any(x => x.GetProperty("name").GetString() == "watchlist"), "connection in force");
        var watchlist = live.EnumerateArray().Single(x => x.GetProperty("name").GetString() == "watchlist");
        Assert.True(watchlist.GetProperty("secretConfigured").GetBoolean());
        Assert.Equal("portal", watchlist.GetProperty("source").GetString());
        Assert.Equal(JsonValueKind.Null, watchlist.GetProperty("problem").ValueKind);
        Assert.DoesNotContain(secret, live.GetRawText(), StringComparison.Ordinal);

        // ADR-071: personal data goes only to a connection approved for it. The deployment's national-register is not;
        // a service whose HTTP step sends the surname there is refused when submitted.
        var seed = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Data", "Seeds"), "TT-*.CountryPack.json").Single();
        var pack = System.Text.Json.Nodes.JsonNode.Parse(await File.ReadAllTextAsync(seed, ct))!;
        var definition = pack["definition"]!;
        var steps = definition["workflow"]!["steps"]!.AsArray();
        var firstId = steps[0]!["id"]!.GetValue<string>();
        steps.Insert(0, System.Text.Json.Nodes.JsonNode.Parse($$"""{ "id": "cir", "type": "http", "next": "{{firstId}}", "http": { "connection": "national-register", "method": "POST", "path": "/person", "body": [ { "name": "surname", "fact": "person.surname" } ] } }"""));
        var supervisor = await TravellerFlow.SignedInAsync(stack, "TT", "supervisor@tt.vnti.test");
        var draft = await supervisor.PostAsJsonAsync("/api/countries/TT/products", new { productCode = pack["productCode"]!.GetValue<string>(), name = pack["name"]!.GetValue<string>(), definition }, ct);
        Assert.True(draft.IsSuccessStatusCode, await draft.Content.ReadAsStringAsync(ct));
        var draftId = (await draft.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("id").GetGuid();
        var refused = await supervisor.PostAsJsonAsync($"/api/countries/TT/products/{draftId}/publish", new { changeNote = "Sends personal data" }, ct);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains("not approved to receive personal data", await refused.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);

        // A connection proposed for personal data shows it once applied.
        var cir = await (await admin.PutAsJsonAsync("/api/countries/TT/workflow/connections/cir", new { baseUrl = "http://simulators:8080/national/v1/TT/", description = "Synthetic civil register", timeoutSeconds = 5, personalData = true, reason = "Civil register lookup." }, ct)).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.True(cir.GetProperty("details").GetProperty("personalData").GetBoolean());
        (await second.PostAsJsonAsync($"/api/countries/TT/workflow/connection-changes/{cir.GetProperty("id").GetGuid()}/decision", new { approve = true }, ct)).EnsureSuccessStatusCode();
        var managed = await admin.GetFromJsonAsync<JsonElement>("/api/countries/TT/workflow/connections/manage", ct);
        Assert.True(managed.EnumerateArray().Single(c => c.GetProperty("name").GetString() == "cir").GetProperty("current").GetProperty("personalData").GetBoolean());
        Assert.False(managed.EnumerateArray().Single(c => c.GetProperty("name").GetString() == "national-register").GetProperty("current").GetProperty("personalData").GetBoolean());

        // Removal is a change like any other.
        var removal = await (await second.PostAsJsonAsync("/api/countries/TT/workflow/connections/watchlist/removal", new { reason = "No longer used." }, ct)).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>(ct);
        (await admin.PostAsJsonAsync($"/api/countries/TT/workflow/connection-changes/{removal.GetProperty("id").GetGuid()}/decision", new { approve = true }, ct)).EnsureSuccessStatusCode();
        await PilotStack.WaitForAsync(() => admin.GetFromJsonAsync<JsonElement>("/api/countries/TT/workflow/connections", ct),
            c => c.EnumerateArray().All(x => x.GetProperty("name").GetString() != "watchlist"), "connection removed");

        // Officers cannot see or change connections.
        var officer = await TravellerFlow.SignedInAsync(stack, "TT", "officer@tt.vnti.test");
        Assert.Equal(HttpStatusCode.Forbidden, (await officer.GetAsync("/api/countries/TT/workflow/connections/manage", ct)).StatusCode);
    }

    private static object Input(string baseUrl, string secret) =>
        new { baseUrl, description = "Synthetic watch list", authHeader = "X-Api-Key", secret, timeoutSeconds = 5, reason = "Synthetic watch list check." };

    private static async Task<HttpClient> SecondAdminAsync(PilotStack stack, HttpClient admin, CancellationToken ct)
    {
        var sim = stack.Client("simulators");
        var email = $"admin2-{Guid.NewGuid():N}@tt.vnti.test";
        (await admin.PostAsJsonAsync("/api/countries/TT/users", new { email, displayName = "Second administrator TT", role = "country-admin" }, ct)).EnsureSuccessStatusCode();
        var mail = await PilotStack.WaitForAsync(() => sim.GetFromJsonAsync<JsonElement>($"/notifications/v1/messages?to={Uri.EscapeDataString(email)}", ct), m => m.GetArrayLength() > 0, "invitation e-mail");
        var code = mail[0].GetProperty("body").GetString()!.Split(' ').First(w => w.Length == 11 && w.EndsWith('.')).TrimEnd('.');
        var node = stack.Client("TT");
        (await node.PostAsJsonAsync("/auth/v1/accept-invitation", new { email, code, password = NewPassword }, ct)).EnsureSuccessStatusCode();
        PilotStack.UseToken(node, await PilotStack.SignInAsync(node, "/auth/v1/login", email, NewPassword));
        return node;
    }
}
