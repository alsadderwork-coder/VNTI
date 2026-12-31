using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Vnti.Simulation.Api;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// Ahmad, 18 Dec 2026: a "Technical Admin" per country holding every staff permission of the country. The role is the
/// union of the node staff roles: cases, services, workflows, users, roles, settings, integrations, reports, and the
/// citizen profile work the home service accepts from the country's staff token. It is not offered to integration clients.
/// </summary>
public sealed class TechnicalAdminTests(PostgresFixture postgres)
{
    private const string NewPassword = "synthetic-technical-admin-password-7";

    [Fact]
    public async Task Technical_admin_opens_every_country_staff_area_and_nothing_of_another_country()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var sim = stack.Client("simulators");
        var admin = await TravellerFlow.SignedInAsync(stack, "TT", "admin@tt.vnti.test");

        var roles = await admin.GetFromJsonAsync<JsonElement>("/api/countries/TT/roles/assignable", ct);
        Assert.Contains(roles.EnumerateArray(), r => r.GetString() == "technical-admin");

        var email = $"technical-admin-{Guid.NewGuid():N}@tt.vnti.test";
        (await admin.PostAsJsonAsync("/api/countries/TT/users", new { email, displayName = "Technical Admin TT", role = "technical-admin" }, ct)).EnsureSuccessStatusCode();
        var mail = await PilotStack.WaitForAsync(() => sim.GetFromJsonAsync<JsonElement>($"/notifications/v1/messages?to={Uri.EscapeDataString(email)}", ct), m => m.GetArrayLength() > 0, "invitation e-mail");
        var code = mail[0].GetProperty("body").GetString()!.Split(' ').First(w => w.Length == 11 && w.EndsWith('.')).TrimEnd('.');
        var node = stack.Client("TT");
        (await node.PostAsJsonAsync("/auth/v1/accept-invitation", new { email, code, password = NewPassword }, ct)).EnsureSuccessStatusCode();
        var token = await PilotStack.SignInAsync(node, "/auth/v1/login", email, NewPassword);
        PilotStack.UseToken(node, token);

        // Case work, services, workflows, administration, integrations and reports of TT.
        foreach (var path in new[]
        {
            "/api/countries/TT/applications", "/api/countries/TT/products", "/api/countries/TT/forms", "/api/countries/TT/workflow/catalogue",
            "/api/countries/TT/users", "/api/countries/TT/roles", "/api/countries/TT/settings", "/api/countries/TT/integration-clients",
            "/api/countries/TT/integrations/settings", "/api/countries/TT/cross-border-requests/incoming",
            "/api/countries/TT/audit/verify", "/api/countries/TT/reports/operations",
        })
        {
            var response = await node.GetAsync(path, ct);
            Assert.True(response.IsSuccessStatusCode, $"{path}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync(ct)}");
        }

        // The same token opens TT's citizen profile work at its home service, trust store included.
        var homeTt = stack.Client("home-tt");
        PilotStack.UseToken(homeTt, token);
        foreach (var path in new[] { "/api/platform/duplicates", "/api/platform/continuity", "/api/platform/data-requests", "/api/platform/audit/verify", "/api/platform/trust-anchors" })
        {
            var response = await homeTt.GetAsync(path, ct);
            Assert.True(response.IsSuccessStatusCode, $"{path}: {(int)response.StatusCode}");
        }

        // ADR-097: a colleague's certificate is in use at once, and the other holders of the permission are told, not the colleague.
        var colleague = stack.Client("home-tt");
        PilotStack.UseToken(colleague, await PilotStack.SignInAsync(colleague, "/auth/v1/platform/login", "admin@platform.vnti.test", PilotStack.Password));
        async Task AddAsync(HttpClient by, string state) => (await by.PostAsJsonAsync("/api/platform/trust-anchors", new { issuingCountry = state, certificate = new SyntheticChipIssuer().TrustMaterialFor(state).Certificate, source = "test: handed over by the government" }, ct)).EnsureSuccessStatusCode();
        await AddAsync(homeTt, "GHA");
        await AddAsync(colleague, "KEN");
        var notices = await PilotStack.WaitForAsync(() => node.GetFromJsonAsync<JsonElement>("/api/countries/TT/staff-notifications", ct), n => n.GetProperty("items").EnumerateArray().Any(i => i.GetProperty("message").GetString()!.Contains("KEN", StringComparison.Ordinal)), "trust store notice");
        var notice = Assert.Single(notices.GetProperty("items").EnumerateArray(), i => i.GetProperty("code").GetString()?.StartsWith("trust-store", StringComparison.Ordinal) == true);
        Assert.Equal("trust-store-added", notice.GetProperty("code").GetString());

        // Never another country: not JM's node, not JM's home service.
        Assert.NotEqual(HttpStatusCode.OK, (await node.GetAsync("/api/countries/JM/applications", ct)).StatusCode);
        var homeJm = stack.Client("home-jm");
        PilotStack.UseToken(homeJm, token);
        Assert.Equal(HttpStatusCode.Unauthorized, (await homeJm.GetAsync("/api/platform/duplicates", ct)).StatusCode);

        // Outside systems cannot be given the role.
        var options = await admin.GetFromJsonAsync<JsonElement>("/api/countries/TT/integration-clients/options", ct);
        Assert.DoesNotContain("technical-admin", options.GetRawText(), StringComparison.Ordinal);
    }
}
