using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// ADR-052: one staff account per country. A staff member signs in at the node; the same country's home service accepts
/// that token for citizen profile work, with only the home permissions the profile permissions map to.
/// </summary>
public sealed class CountryStaffTests(PostgresFixture postgres)
{
    private const string NewPassword = "synthetic-profile-reviewer-password-7";

    [Fact]
    public async Task Home_service_accepts_its_own_countrys_staff_token_for_profile_work_only()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var sim = stack.Client("simulators");
        var admin = await TravellerFlow.SignedInAsync(stack, "TT", "admin@tt.vnti.test");

        // A citizen profile reviewer is an ordinary TT staff account with a profile role.
        var email = $"profile-reviewer-{Guid.NewGuid():N}@tt.vnti.test";
        (await admin.PostAsJsonAsync("/api/countries/TT/users", new { email, displayName = "Profile reviewer", role = "profile-reviewer" }, ct)).EnsureSuccessStatusCode();
        var mail = await PilotStack.WaitForAsync(() => sim.GetFromJsonAsync<JsonElement>($"/notifications/v1/messages?to={Uri.EscapeDataString(email)}", ct), m => m.GetArrayLength() > 0, "invitation e-mail");
        var code = mail[0].GetProperty("body").GetString()!.Split(' ').First(w => w.Length == 11 && w.EndsWith('.')).TrimEnd('.');
        var node = stack.Client("TT");
        (await node.PostAsJsonAsync("/auth/v1/accept-invitation", new { email, code, password = NewPassword }, ct)).EnsureSuccessStatusCode();
        var token = await PilotStack.SignInAsync(node, "/auth/v1/login", email, NewPassword);

        // Its token opens the TT home service's duplicate, continuity and data request queues and the profile audit chains.
        var homeTt = stack.Client("home-tt");
        PilotStack.UseToken(homeTt, token);
        (await homeTt.GetAsync("/api/platform/duplicates", ct)).EnsureSuccessStatusCode();
        (await homeTt.GetAsync("/api/platform/continuity", ct)).EnsureSuccessStatusCode();
        (await homeTt.GetAsync("/api/platform/data-requests", ct)).EnsureSuccessStatusCode();
        (await homeTt.GetAsync("/api/platform/audit/verify", ct)).EnsureSuccessStatusCode();

        // Nothing its role does not map to: the trust store, home staff administration.
        Assert.Equal(HttpStatusCode.Forbidden, (await homeTt.GetAsync("/api/platform/trust-anchors", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await homeTt.GetAsync("/api/platform/users", ct)).StatusCode);

        // Another country's home service does not accept it.
        var homeJm = stack.Client("home-jm");
        PilotStack.UseToken(homeJm, token);
        Assert.Equal(HttpStatusCode.Unauthorized, (await homeJm.GetAsync("/api/platform/duplicates", ct)).StatusCode);

        // Node permissions never cross: an officer, and a country administrator holding audit.read and users.manage at the node.
        var officerToken = await PilotStack.SignInAsync(stack.Client("TT"), "/auth/v1/login", "officer@tt.vnti.test", PilotStack.Password);
        var asOfficer = stack.Client("home-tt");
        PilotStack.UseToken(asOfficer, officerToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await asOfficer.GetAsync("/api/platform/duplicates", ct)).StatusCode);
        var adminToken = await PilotStack.SignInAsync(stack.Client("TT"), "/auth/v1/login", "admin@tt.vnti.test", PilotStack.Password);
        var asAdmin = stack.Client("home-tt");
        PilotStack.UseToken(asAdmin, adminToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await asAdmin.GetAsync("/api/platform/audit/verify", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await asAdmin.GetAsync("/api/platform/users", ct)).StatusCode);

        // A staff token of another country's node is refused.
        var forged = stack.Client("home-tt");
        var jmToken = await PilotStack.SignInAsync(stack.Client("JM"), "/auth/v1/login", "admin@jm.vnti.test", PilotStack.Password);
        PilotStack.UseToken(forged, jmToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await forged.GetAsync("/api/platform/duplicates", ct)).StatusCode);
    }
}
