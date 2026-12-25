using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Vnti.Infra.Security;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// ADR-038 and ADR-039 end to end on JM: per-person exceptions take effect at the next sign-in, country settings and
/// integration clients need a second administrator, an integration client works only from its networks, blocks
/// are copied into a submitted version, a dry run stores nothing, a human task offers only its configured outcomes
/// and the run is listed without personal data. Synthetic data only.
/// </summary>
public sealed class AccessAndAuthoringTests(PostgresFixture postgres)
{
    private static readonly string[] ReadScope = ["applications.read"];
    private static readonly string[] DecideScope = ["applications.decide"];
    private static readonly string[] ClientNetwork = ["203.0.113.0/24"];
    private static readonly string[] Everywhere = ["0.0.0.0/0"];

    private static async Task<Guid> AccountIdAsync(HttpClient admin, string email, CancellationToken ct) =>
        (await admin.GetFromJsonAsync<JsonElement>("/api/countries/JM/users", ct)).EnumerateArray().First(u => u.GetProperty("email").GetString() == email).GetProperty("id").GetGuid();

    private static async Task GrantAsync(HttpClient admin, Guid accountId, string permission, CancellationToken ct)
    {
        var response = await admin.PostAsJsonAsync($"/api/countries/JM/users/{accountId}/exceptions", new { permission, grant = true, startsAt = (DateTimeOffset?)null, endsAt = (DateTimeOffset?)null, reason = "Cover for the integration test" }, ct);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(ct));
    }

    private static HttpRequestMessage From(HttpMethod method, string path, string address, HttpContent? content = null, string? token = null)
    {
        var request = new HttpRequestMessage(method, path) { Content = content };
        request.Headers.Add(PilotStack.TestAddressHeader, address);
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return request;
    }

    [Fact]
    public async Task Exceptions_settings_and_integration_clients_follow_dual_control_and_network_rules()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var admin = await TravellerFlow.SignedInAsync(stack, "JM", "admin@jm.vnti.test");

        // The role editor lists the seeded roles with their holders; the catalogue groups permissions by module.
        var roles = await admin.GetFromJsonAsync<JsonElement>("/api/countries/JM/roles", ct);
        Assert.Contains(roles.EnumerateArray(), r => r.GetProperty("code").GetString() == "officer" && r.GetProperty("builtIn").GetBoolean() && r.GetProperty("holders").GetInt32() >= 1);
        Assert.NotEqual(0, (await admin.GetFromJsonAsync<JsonElement>("/api/countries/JM/roles/catalogue", ct)).GetArrayLength());

        // A time-bound grant reaches the officer at the next sign-in; nobody grants themselves anything.
        var officerId = await AccountIdAsync(admin, "officer@jm.vnti.test", ct);
        var adminId = await AccountIdAsync(admin, "admin@jm.vnti.test", ct);
        var before = await TravellerFlow.SignedInAsync(stack, "JM", "officer@jm.vnti.test");
        Assert.Equal(HttpStatusCode.Forbidden, (await before.GetAsync("/api/countries/JM/retention", ct)).StatusCode);
        await GrantAsync(admin, officerId, "reports.read", ct);
        var self = await admin.PostAsJsonAsync($"/api/countries/JM/users/{adminId}/exceptions", new { permission = "reports.read", grant = true, reason = "Granting myself" }, ct);
        Assert.False(self.IsSuccessStatusCode);
        var after = await TravellerFlow.SignedInAsync(stack, "JM", "officer@jm.vnti.test");
        Assert.Equal(HttpStatusCode.OK, (await after.GetAsync("/api/countries/JM/retention", ct)).StatusCode);
        var access = await admin.GetFromJsonAsync<JsonElement>($"/api/countries/JM/users/{officerId}/access", ct);
        Assert.Contains(access.GetProperty("effective").EnumerateArray(), p => p.GetString() == "reports.read");

        // A second administrator for the dual-control steps: the supervisor, through exceptions.
        var supervisorId = await AccountIdAsync(admin, "supervisor@jm.vnti.test", ct);
        await GrantAsync(admin, supervisorId, "settings.manage", ct);
        await GrantAsync(admin, supervisorId, "integration-clients.manage", ct);
        var second = await TravellerFlow.SignedInAsync(stack, "JM", "supervisor@jm.vnti.test");

        // Country settings: draft, submit, activation by someone else, then the sign-in page shows the branding.
        var draft = await admin.PostAsJsonAsync("/api/countries/JM/settings", new
        {
            name = "Launch look",
            description = "Branding for the pilot",
            body = new { branding = new { title = "Jamaica pre-clearance", primary = "#0b6e4f", loginBackdrop = "globe" }, caseHandling = new { defaultDueHours = 48, rfiDefaultDays = 10, queuePageSize = 25 }, evidence = new { minFaceMatchConfidence = 0.8m } },
        }, ct);
        Assert.True(draft.IsSuccessStatusCode, await draft.Content.ReadAsStringAsync(ct));
        var settingsId = (await draft.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("id").GetGuid();
        (await admin.PostAsync($"/api/countries/JM/settings/{settingsId}/submit", null, ct)).EnsureSuccessStatusCode();
        Assert.False((await admin.PostAsync($"/api/countries/JM/settings/{settingsId}/activate", null, ct)).IsSuccessStatusCode);
        (await second.PostAsync($"/api/countries/JM/settings/{settingsId}/activate", null, ct)).EnsureSuccessStatusCode();
        var anonymous = stack.Client("JM");
        var integration = stack.IntegrationClient("JM"); // ADR-044: the token comes from Integration, the case API is on Main
        var branding = await anonymous.GetFromJsonAsync<JsonElement>("/settings/v1/branding", ct);
        Assert.Equal("Jamaica pre-clearance", branding.GetProperty("branding").GetProperty("title").GetString());

        // ADR-081: the country's traveller service gets the title with the country profile, for its portal and for the app.
        var home = stack.Client("home");
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/settings/v1/branding", ct),
            b => b.GetProperty("branding") is { ValueKind: JsonValueKind.Object } b2 && b2.GetProperty("title").GetString() == "Jamaica pre-clearance", "title at the home service");
        var profiles = await home.GetFromJsonAsync<JsonElement>("/country-profiles", ct);
        Assert.Equal("Jamaica pre-clearance", profiles.EnumerateArray().Single(p => p.GetProperty("country").GetString() == "JM").GetProperty("title").GetProperty("en").GetString());

        // An integration client: secret shown once, no token until a second administrator approves it.
        var created = await admin.PostAsJsonAsync("/api/countries/JM/integration-clients", new { name = "Airline portal", description = "Synthetic carrier", scopes = ReadScope, networks = ClientNetwork }, ct);
        Assert.True(created.IsSuccessStatusCode, await created.Content.ReadAsStringAsync(ct));
        var issued = await created.Content.ReadFromJsonAsync<JsonElement>(ct);
        var clientId = issued.GetProperty("client").GetProperty("clientId").GetString()!;
        var clientKey = issued.GetProperty("secret").GetString()!;
        var totpKey = issued.GetProperty("totpKey").GetString()!;
        var id = issued.GetProperty("client").GetProperty("id").GetGuid();
        Assert.False((await admin.PostAsJsonAsync("/api/countries/JM/integration-clients", new { name = "Too wide", scopes = ReadScope, networks = Everywhere }, ct)).IsSuccessStatusCode);
        Assert.False((await admin.PostAsJsonAsync("/api/countries/JM/integration-clients", new { name = "Too strong", scopes = DecideScope, networks = ClientNetwork }, ct)).IsSuccessStatusCode);

        FormUrlEncodedContent Credentials() => new(new Dictionary<string, string> { ["grant_type"] = "client_credentials", ["client_id"] = clientId, ["client_secret"] = clientKey, ["totp"] = Totp.CodeAt(totpKey, Totp.StepAt(DateTimeOffset.UtcNow)) });
        Assert.Equal(HttpStatusCode.Unauthorized, (await integration.SendAsync(From(HttpMethod.Post, "/integration/v1/token", "203.0.113.5", Credentials()), ct)).StatusCode);
        Assert.False((await admin.PostAsync($"/api/countries/JM/integration-clients/{id}/approve", null, ct)).IsSuccessStatusCode);
        (await second.PostAsync($"/api/countries/JM/integration-clients/{id}/approve", null, ct)).EnsureSuccessStatusCode();
        var listed = (await admin.GetFromJsonAsync<JsonElement>("/api/countries/JM/integration-clients", ct)).EnumerateArray().Single(c => c.GetProperty("id").GetGuid() == id);
        Assert.Equal("Country administrator", listed.GetProperty("createdByName").GetString());
        Assert.Equal("Supervisor", listed.GetProperty("approvedByName").GetString());

        // Only from its network: a token outside it is refused, and a token used from elsewhere is refused too.
        Assert.Equal(HttpStatusCode.Unauthorized, (await integration.SendAsync(From(HttpMethod.Post, "/integration/v1/token", "198.51.100.9", Credentials()), ct)).StatusCode);
        var tokenResponse = await integration.SendAsync(From(HttpMethod.Post, "/integration/v1/token", "203.0.113.5", Credentials()), ct);
        Assert.True(tokenResponse.IsSuccessStatusCode, await tokenResponse.Content.ReadAsStringAsync(ct));
        var token = (await tokenResponse.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("access_token").GetString()!;
        Assert.Equal(HttpStatusCode.OK, (await anonymous.SendAsync(From(HttpMethod.Get, "/api/countries/JM/applications", "203.0.113.5", token: token), ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await anonymous.SendAsync(From(HttpMethod.Get, "/api/countries/JM/applications", "198.51.100.9", token: token), ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await anonymous.SendAsync(From(HttpMethod.Get, "/api/countries/JM/products", "203.0.113.5", token: token), ct)).StatusCode);

        // Suspension takes effect on the next call, without waiting for the token to expire.
        (await admin.PostAsJsonAsync($"/api/countries/JM/integration-clients/{id}/suspend", new { reason = "Carrier contract paused" }, ct)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await anonymous.SendAsync(From(HttpMethod.Get, "/api/countries/JM/applications", "203.0.113.5", token: token), ct)).StatusCode);
    }

    [Fact]
    public async Task Blocks_dry_run_outcomes_and_runs_work_through_the_designer_api()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var home = stack.Client("home");
        var sim = stack.Client("simulators");
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");
        var supervisor = await TravellerFlow.SignedInAsync(stack, "JM", "supervisor@jm.vnti.test");
        var second = await TravellerFlow.SignedInAsync(stack, "JM", "supervisor2@jm.vnti.test");

        var catalogue = await supervisor.GetFromJsonAsync<JsonElement>("/api/countries/JM/workflow/catalogue", ct);
        Assert.Contains(catalogue.GetProperty("stepTypes").EnumerateArray(), s => s.GetProperty("code").GetString() == "http");

        // A reusable block, published under dual control.
        var block = await supervisor.PostAsJsonAsync("/api/countries/JM/workflow/blocks", new
        {
            code = "tell-traveller",
            name = "Tell the traveller",
            description = "Lets the traveller know checks have started",
            steps = new object[]
            {
                new { id = "tell", type = "notification", next = "done", notification = new { message = "Your checks have started." } },
                new { id = "done", type = "end" },
            },
        }, ct);
        Assert.True(block.IsSuccessStatusCode, await block.Content.ReadAsStringAsync(ct));
        var blockId = (await block.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("id").GetGuid();
        (await supervisor.PostAsJsonAsync($"/api/countries/JM/workflow/blocks/{blockId}/submit", new { changeNote = "First version" }, ct)).EnsureSuccessStatusCode();
        Assert.False((await supervisor.PostAsync($"/api/countries/JM/workflow/blocks/{blockId}/approve", null, ct)).IsSuccessStatusCode);
        (await second.PostAsync($"/api/countries/JM/workflow/blocks/{blockId}/approve", null, ct)).EnsureSuccessStatusCode();

        // A version that starts with the block and whose officer may only refuse or ask for information.
        var current = (await supervisor.GetFromJsonAsync<JsonElement>("/api/countries/JM/products", ct)).EnumerateArray().First(p => p.GetProperty("status").GetString() == "Published");
        var definition = JsonNode.Parse(current.GetProperty("definitionJson").GetString()!)!.AsObject();
        var steps = definition["workflow"]!["steps"]!.AsArray();
        var firstId = steps[0]!["id"]!.GetValue<string>();
        foreach (var step in steps.Where(s => s!["type"]!.GetValue<string>() == "humanTask"))
        {
            step!["outcomes"] = JsonNode.Parse("""[{ "outcome": "refuse" }, { "outcome": "requestInformation" }]""");
        }

        steps.Insert(0, JsonNode.Parse($$"""{ "id": "pre", "type": "block", "block": "tell-traveller", "blockVersion": 1, "next": "{{firstId}}" }"""));
        var validation = await (await supervisor.PostAsJsonAsync("/api/countries/JM/workflow/validate", new { definition }, ct)).Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.Equal(0, validation.GetProperty("issues").GetArrayLength());
        var created = await supervisor.PostAsJsonAsync("/api/countries/JM/products", new { productCode = current.GetProperty("productCode").GetString(), name = "JM visit (refuse only)", definition }, ct);
        Assert.True(created.IsSuccessStatusCode, await created.Content.ReadAsStringAsync(ct));
        var draftId = (await created.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("id").GetGuid();

        // A dry run walks the expanded block and stores nothing.
        var cases = await supervisor.GetFromJsonAsync<JsonElement>($"/api/countries/JM/products/{draftId}/dry-run/cases", ct);
        var dryRun = await supervisor.PostAsJsonAsync($"/api/countries/JM/products/{draftId}/dry-run", new { caseId = cases[0].GetProperty("id").GetString(), humanOutcome = "refuse" }, ct);
        Assert.True(dryRun.IsSuccessStatusCode, await dryRun.Content.ReadAsStringAsync(ct));
        var result = await dryRun.Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.Contains(result.GetProperty("steps").EnumerateArray(), s => s.GetProperty("stepId").GetString() == "pre:tell" && s.GetProperty("outcome").GetString() == "not sent");
        Assert.Equal(0, (await supervisor.GetFromJsonAsync<JsonElement>("/api/countries/JM/workflow/runs", ct)).GetProperty("total").GetInt32());

        // Submission needs a change note; the approved version runs the block's copy and keeps the design.
        Assert.False((await supervisor.PostAsync($"/api/countries/JM/products/{draftId}/publish", null, ct)).IsSuccessStatusCode);
        (await supervisor.PostAsJsonAsync($"/api/countries/JM/products/{draftId}/publish", new { changeNote = "Officers may no longer grant this product" }, ct)).EnsureSuccessStatusCode();
        (await second.PostAsync($"/api/countries/JM/products/{draftId}/approve", null, ct)).EnsureSuccessStatusCode();
        var published = (await supervisor.GetFromJsonAsync<JsonElement>("/api/countries/JM/products", ct)).EnumerateArray().First(p => p.GetProperty("id").GetGuid() == draftId);
        Assert.Contains("\"pre:tell\"", published.GetProperty("definitionJson").GetString()!, StringComparison.Ordinal);
        Assert.Contains("tell-traveller", published.GetProperty("designJson").GetString()!, StringComparison.Ordinal);
        Assert.Equal("Officers may no longer grant this product", published.GetProperty("changeNote").GetString());
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.EnumerateArray().Any(p => p.GetProperty("name").GetString() == "JM visit (refuse only)"), "new version in catalogue");

        // OP item 11: the country's own screening workflow, a published block, runs before every service's workflow.
        var admin = await TravellerFlow.SignedInAsync(stack, "JM", "admin@jm.vnti.test");
        await GrantAsync(admin, await AccountIdAsync(admin, "supervisor2@jm.vnti.test", ct), "settings.manage", ct);
        second = await TravellerFlow.SignedInAsync(stack, "JM", "supervisor2@jm.vnti.test");
        var screening = await admin.PostAsJsonAsync("/api/countries/JM/settings", new
        {
            name = "Country screening",
            body = new { branding = new { title = "Jamaica pre-clearance" }, caseHandling = new { defaultDueHours = 48, rfiDefaultDays = 10, queuePageSize = 25, screeningWorkflow = "tell-traveller" } },
        }, ct);
        Assert.True(screening.IsSuccessStatusCode, await screening.Content.ReadAsStringAsync(ct));
        var screeningId = (await screening.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("id").GetGuid();
        (await admin.PostAsync($"/api/countries/JM/settings/{screeningId}/submit", null, ct)).EnsureSuccessStatusCode();
        (await second.PostAsync($"/api/countries/JM/settings/{screeningId}/activate", null, ct)).EnsureSuccessStatusCode();

        // A traveller applies; the officer is offered only the configured outcomes and a grant is refused.
        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, sim, $"wfa-{Guid.NewGuid():N}@example.test", ct));
        await TravellerFlow.ActivateProfileAsync(home, "Amal", $"Auth{Guid.NewGuid():N}"[..12], $"AU{Random.Shared.Next(1000000, 9999999)}", ct);
        await TravellerFlow.ApplyAndPayAsync(home, sim, ["JM"], ct);
        var officer = await TravellerFlow.SignedInAsync(stack, "JM", "officer@jm.vnti.test");
        var queue = await PilotStack.WaitForAsync(() => officer.GetFromJsonAsync<JsonElement>("/api/countries/JM/applications?status=UnderReview", ct), q => q.GetArrayLength() == 1, "JM case under review");
        var caseId = queue[0].GetProperty("id").GetGuid();
        var detail = await officer.GetFromJsonAsync<JsonElement>($"/api/countries/JM/applications/{caseId}", ct);
        Assert.Equal(["refuse", "requestInformation"], detail.GetProperty("allowedOutcomes").EnumerateArray().Select(o => o.GetString()));
        (await officer.PostAsync($"/api/countries/JM/applications/{caseId}/claim", null, ct)).EnsureSuccessStatusCode();
        var grant = await officer.PostAsJsonAsync($"/api/countries/JM/applications/{caseId}/decision", new { outcome = "Grant", reasonCode = "criteria-met", reasonText = (string?)null }, ct);
        Assert.Equal(HttpStatusCode.Conflict, grant.StatusCode);

        // The run is listed without personal data and its history shows the block's step.
        var runs = await officer.GetFromJsonAsync<JsonElement>("/api/countries/JM/workflow/runs?status=WaitingHuman", ct);
        Assert.Equal(1, runs.GetProperty("total").GetInt32());
        var run = runs.GetProperty("items")[0];
        Assert.False(run.TryGetProperty("surname", out _));
        var runDetail = await officer.GetFromJsonAsync<JsonElement>($"/api/countries/JM/workflow/runs/{run.GetProperty("id").GetGuid()}", ct);
        Assert.Contains(runDetail.GetProperty("history").EnumerateArray(), h => h.GetProperty("stepId").GetString() == "pre:tell");
        Assert.Contains(runDetail.GetProperty("history").EnumerateArray(), h => h.GetProperty("stepId").GetString() == "country-screening:tell");
    }
}
