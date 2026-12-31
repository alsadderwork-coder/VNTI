using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Vnti.Infra.Security;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// ADR-055 end to end on JM: attribute rules on top of roles. An extra role adds its permissions at the next sign-in;
/// a person's networks are checked on every call; an access period that has ended stops sign-in; a grant above the
/// person's risk ceiling is refused while someone without one may grant; an outside system gets its roles'
/// permissions and nothing outside its access period. The risk matrix builder's live test runs an unsaved matrix.
/// </summary>
public sealed class AttributeAccessTests(PostgresFixture postgres)
{
    private static readonly string[] Office = ["203.0.113.0/24"];
    private static readonly string[] SupervisorRole = ["supervisor"];
    private static readonly string[] OfficerRole = ["officer"];
    private static readonly string[] AdminRole = ["country-admin"];
    private static readonly string[] NoSuchRole = ["nobody"];

    private static async Task<Guid> AccountIdAsync(HttpClient admin, string email, CancellationToken ct) =>
        (await admin.GetFromJsonAsync<JsonElement>("/api/countries/JM/users", ct)).EnumerateArray().First(u => u.GetProperty("email").GetString() == email).GetProperty("id").GetGuid();

    private static HttpRequestMessage From(HttpMethod method, string path, string address, string? token = null, HttpContent? content = null)
    {
        var request = new HttpRequestMessage(method, path) { Content = content };
        request.Headers.Add(PilotStack.TestAddressHeader, address);
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return request;
    }

    private static async Task SetAsync(HttpClient admin, Guid id, object body, CancellationToken ct)
    {
        var response = await admin.PutAsJsonAsync($"/api/countries/JM/users/{id}/attributes", body, ct);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(ct));
    }

    [Fact]
    public async Task Attribute_rules_apply_on_sign_in_every_call_and_every_grant()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var admin = await TravellerFlow.SignedInAsync(stack, "JM", "admin@jm.vnti.test");
        var officerId = await AccountIdAsync(admin, "officer@jm.vnti.test", ct);
        var adminId = await AccountIdAsync(admin, "admin@jm.vnti.test", ct);

        // Nobody sets their own rules; the administrator role is never an extra role.
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.PutAsJsonAsync($"/api/countries/JM/users/{adminId}/attributes", new { extraRoles = SupervisorRole, reason = "Myself" }, ct)).StatusCode);
        Assert.False((await admin.PutAsJsonAsync($"/api/countries/JM/users/{officerId}/attributes", new { extraRoles = AdminRole, reason = "Too much" }, ct)).IsSuccessStatusCode);

        // An extra role: the supervisor's permissions reach the officer at the next sign-in.
        await SetAsync(admin, officerId, new { extraRoles = SupervisorRole, reason = "Covers the supervisor this week" }, ct);
        var access = await admin.GetFromJsonAsync<JsonElement>($"/api/countries/JM/users/{officerId}/access", ct);
        Assert.Contains(access.GetProperty("effective").EnumerateArray(), p => p.GetString() == "products.manage");
        Assert.Equal(["supervisor"], access.GetProperty("attributes").GetProperty("extraRoles").EnumerateArray().Select(r => r.GetString()));

        // Networks: the same token works from the office and is refused from anywhere else.
        var anonymous = stack.Client("JM");
        var token = await PilotStack.SignInAsync(anonymous, "/auth/v1/login", "officer@jm.vnti.test", PilotStack.Password);
        await SetAsync(admin, officerId, new { extraRoles = SupervisorRole, networks = Office, reason = "Office only" }, ct);
        Assert.Equal(HttpStatusCode.OK, (await anonymous.SendAsync(From(HttpMethod.Get, "/api/countries/JM/applications", "203.0.113.7", token), ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await anonymous.SendAsync(From(HttpMethod.Get, "/api/countries/JM/applications", "198.51.100.9", token), ct)).StatusCode);
        var outside = await anonymous.SendAsync(From(HttpMethod.Post, "/auth/v1/login", "198.51.100.9", content: JsonContent.Create(new { email = "officer@jm.vnti.test", password = PilotStack.Password })), ct);
        Assert.False(outside.IsSuccessStatusCode);

        // An access period that has ended: no sign-in from anywhere.
        await SetAsync(admin, officerId, new { accessFrom = DateTimeOffset.UtcNow.AddDays(-10), accessUntil = DateTimeOffset.UtcNow.AddMinutes(-1), reason = "Contract ended" }, ct);
        var ended = await anonymous.SendAsync(From(HttpMethod.Post, "/auth/v1/login", "203.0.113.7", content: JsonContent.Create(new { email = "officer@jm.vnti.test", password = PilotStack.Password })), ct);
        Assert.False(ended.IsSuccessStatusCode);

        // A risk ceiling: the country rates every case of its service critical; a medium ceiling cannot grant it.
        var supervisorId = await AccountIdAsync(admin, "supervisor@jm.vnti.test", ct);
        await SetAsync(admin, officerId, new { maxGrantRisk = "medium", reason = "New officer, medium risk at most" }, ct);
        (await admin.PostAsJsonAsync($"/api/countries/JM/users/{supervisorId}/exceptions", new { permission = "settings.manage", grant = true, reason = "Second approver" }, ct)).EnsureSuccessStatusCode();
        var second = await TravellerFlow.SignedInAsync(stack, "JM", "supervisor@jm.vnti.test");
        var matrix = new
        {
            size = 5,
            method = "worstCell",
            cells = Enumerable.Range(1, 5).SelectMany(l => Enumerable.Range(1, 5).Select(s => l * s >= 20 ? "critical" : l * s >= 10 ? "high" : l * s >= 5 ? "medium" : "low")).ToArray(),
            criteria = new[]
            {
                new { id = "every-case", name = "Every pre-clearance case", axis = "cell", score = 0, likelihood = 5, severity = 4, when = new { combine = "and", rules = new[] { new { field = "application.productCode", @operator = "equals", value = "JM-PRECLEARANCE" } } } },
            },
        };
        var test = await admin.PostAsJsonAsync("/api/countries/JM/settings/risk/test", new { matrix, facts = new Dictionary<string, string> { ["application.productCode"] = "JM-PRECLEARANCE" } }, ct);
        test.EnsureSuccessStatusCode();
        var tested = await test.Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.Equal(0, tested.GetProperty("problems").GetArrayLength());
        Assert.Equal("critical", tested.GetProperty("result").GetProperty("level").GetString());
        var draft = await admin.PostAsJsonAsync("/api/countries/JM/settings", new { name = "Strict risk", body = new { risk = matrix } }, ct);
        Assert.True(draft.IsSuccessStatusCode, await draft.Content.ReadAsStringAsync(ct));
        var settingsId = (await draft.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("id").GetGuid();
        (await admin.PostAsync($"/api/countries/JM/settings/{settingsId}/submit", null, ct)).EnsureSuccessStatusCode();
        (await second.PostAsync($"/api/countries/JM/settings/{settingsId}/activate", null, ct)).EnsureSuccessStatusCode();

        var home = stack.Client("home");
        var sim = stack.Client("simulators");
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() >= 1, "catalogue mirror");

        // ADR-069/070: the seeded service places the risk-by-nationality block, whose steps name library matrices; a
        // risk step that names none runs the country default, so this version puts one in place of the block.
        await TravellerFlow.PublishVersionAsync(stack, "JM", d =>
        {
            var steps = d["workflow"]!["steps"]!.AsArray();
            var block = steps.Single(s => s!["id"]!.GetValue<string>() == "risk")!;
            block.ReplaceWith(new System.Text.Json.Nodes.JsonObject { ["id"] = "risk", ["type"] = "activity", ["activity"] = "riskAssessment", ["next"] = block["next"]!.GetValue<string>() });
        }, ct, home);
        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, sim, $"abac-{Guid.NewGuid():N}@example.test", ct));
        await TravellerFlow.ActivateProfileAsync(home, "Rana", $"Abac{Guid.NewGuid():N}"[..12], $"AB{Random.Shared.Next(1000000, 9999999)}", ct);
        await TravellerFlow.ApplyAndPayAsync(home, sim, ["JM"], ct);
        var officer = await TravellerFlow.SignedInAsync(stack, "JM", "officer@jm.vnti.test");
        var queue = await PilotStack.WaitForAsync(() => officer.GetFromJsonAsync<JsonElement>("/api/countries/JM/applications?status=UnderReview", ct), q => q.GetArrayLength() == 1, "JM case under review");
        var caseId = queue[0].GetProperty("id").GetGuid();
        Assert.Equal("critical", queue[0].GetProperty("riskLevel").GetString());
        (await officer.PostAsync($"/api/countries/JM/applications/{caseId}/claim", null, ct)).EnsureSuccessStatusCode();
        var grant = await officer.PostAsJsonAsync($"/api/countries/JM/applications/{caseId}/decision", new { outcome = "Grant", reasonCode = "criteria-met", reasonText = (string?)null }, ct);
        Assert.Equal(HttpStatusCode.Forbidden, grant.StatusCode);
        Assert.Contains("risk", await grant.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);

        // Someone without a ceiling grants it once the officer lets go of the case.
        (await officer.PostAsync($"/api/countries/JM/applications/{caseId}/release", null, ct)).EnsureSuccessStatusCode();
        var other = await TravellerFlow.SignedInAsync(stack, "JM", "supervisor2@jm.vnti.test");
        (await other.PostAsync($"/api/countries/JM/applications/{caseId}/claim", null, ct)).EnsureSuccessStatusCode();
        var granted = await other.PostAsJsonAsync($"/api/countries/JM/applications/{caseId}/decision", new { outcome = "Grant", reasonCode = "criteria-met", reasonText = (string?)"Checked by a supervisor." }, ct);
        Assert.True(granted.IsSuccessStatusCode, await granted.Content.ReadAsStringAsync(ct));
    }

    [Fact]
    public async Task An_outside_system_holds_its_roles_within_its_access_period()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var admin = await TravellerFlow.SignedInAsync(stack, "JM", "admin@jm.vnti.test");
        var supervisorId = await AccountIdAsync(admin, "supervisor@jm.vnti.test", ct);
        (await admin.PostAsJsonAsync($"/api/countries/JM/users/{supervisorId}/exceptions", new { permission = "integration-clients.manage", grant = true, reason = "Second approver" }, ct)).EnsureSuccessStatusCode();
        var second = await TravellerFlow.SignedInAsync(stack, "JM", "supervisor@jm.vnti.test");

        // The editor offers roles with the permissions an outside system would get from them.
        var options = await admin.GetFromJsonAsync<JsonElement>("/api/countries/JM/integration-clients/options", ct);
        var officerOption = options.GetProperty("systemRoles").EnumerateArray().Single(r => r.GetProperty("code").GetString() == "officer");
        Assert.Equal(["applications.read", "citizens.read"], officerOption.GetProperty("permissions").EnumerateArray().Select(p => p.GetString()));
        Assert.False((await admin.PostAsJsonAsync("/api/countries/JM/integration-clients", new { name = "Unknown role", roles = NoSuchRole, scopes = Array.Empty<string>(), networks = Office }, ct)).IsSuccessStatusCode);

        var created = await admin.PostAsJsonAsync("/api/countries/JM/integration-clients", new { name = "Case mirror", roles = OfficerRole, scopes = Array.Empty<string>(), networks = Office, accessUntil = DateTimeOffset.UtcNow.AddDays(30) }, ct);
        Assert.True(created.IsSuccessStatusCode, await created.Content.ReadAsStringAsync(ct));
        var issued = await created.Content.ReadFromJsonAsync<JsonElement>(ct);
        var id = issued.GetProperty("client").GetProperty("id").GetGuid();
        var clientId = issued.GetProperty("client").GetProperty("clientId").GetString()!;
        var secret = issued.GetProperty("secret").GetString()!;
        var totpKey = issued.GetProperty("totpKey").GetString()!;
        (await second.PostAsync($"/api/countries/JM/integration-clients/{id}/approve", null, ct)).EnsureSuccessStatusCode();

        var integration = stack.IntegrationClient("JM");
        var main = stack.Client("JM");
        var step = Totp.StepAt(DateTimeOffset.UtcNow);
        FormUrlEncodedContent Credentials(long at) => new(new Dictionary<string, string> { ["grant_type"] = "client_credentials", ["client_id"] = clientId, ["client_secret"] = secret, ["totp"] = Totp.CodeAt(totpKey, at) });
        var tokenResponse = await integration.SendAsync(From(HttpMethod.Post, "/integration/v1/token", "203.0.113.5", content: Credentials(step)), ct);
        Assert.True(tokenResponse.IsSuccessStatusCode, await tokenResponse.Content.ReadAsStringAsync(ct));
        var token = await tokenResponse.Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.Contains(token.GetProperty("scope").GetString()!.Split(' '), s => s == "applications.read");
        var bearer = token.GetProperty("access_token").GetString()!;
        Assert.Equal(HttpStatusCode.OK, (await main.SendAsync(From(HttpMethod.Get, "/api/countries/JM/applications", "203.0.113.5", bearer), ct)).StatusCode);

        // The period ends (a change that needs approval again): calls with the old token stop at once.
        var update = await admin.PutAsJsonAsync($"/api/countries/JM/integration-clients/{id}", new { name = "Case mirror", roles = OfficerRole, scopes = Array.Empty<string>(), networks = Office, accessFrom = DateTimeOffset.UtcNow.AddDays(-2), accessUntil = DateTimeOffset.UtcNow.AddMinutes(-1) }, ct);
        Assert.True(update.IsSuccessStatusCode, await update.Content.ReadAsStringAsync(ct));
        (await second.PostAsync($"/api/countries/JM/integration-clients/{id}/approve", null, ct)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await main.SendAsync(From(HttpMethod.Get, "/api/countries/JM/applications", "203.0.113.5", bearer), ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await integration.SendAsync(From(HttpMethod.Post, "/integration/v1/token", "203.0.113.5", content: Credentials(step + 1)), ct)).StatusCode);
    }
}
