using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// Staff administration (FR-ADM-001, FR-ADM-002): a country administrator manages that node's
/// officers without reading cases; a platform administrator manages platform staff only. New staff
/// accept an e-mailed invitation and choose their own password.
/// </summary>
public sealed class StaffAdministrationTests(PostgresFixture postgres)
{
    private const string NewPassword = "synthetic-new-staff-password-7";

    [Fact]
    public async Task Country_and_platform_administrators_manage_their_own_staff()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var sim = stack.Client("simulators");
        var admin = await TravellerFlow.SignedInAsync(stack, "TT", "admin@tt.vnti.test");

        // The country administrator sees staff, not cases.
        var users = await admin.GetFromJsonAsync<JsonElement>("/api/countries/TT/users", ct);
        Assert.Equal(4, users.GetArrayLength());
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync("/api/countries/TT/applications", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync("/api/countries/JM/users", ct)).StatusCode);
        var officer = await TravellerFlow.SignedInAsync(stack, "TT", "officer@tt.vnti.test");
        Assert.Equal(HttpStatusCode.Forbidden, (await officer.GetAsync("/api/countries/TT/users", ct)).StatusCode);

        // Invite an officer; the account cannot sign in until the invitation is accepted.
        var email = $"new-officer-{Guid.NewGuid():N}@tt.vnti.test";
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/countries/TT/users", new { email, displayName = "New officer", role = "platform-admin" }, ct)).StatusCode);
        var invited = await (await admin.PostAsJsonAsync("/api/countries/TT/users", new { email, displayName = "New officer", role = "officer" }, ct)).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.True(invited.GetProperty("invitationPending").GetBoolean());
        var id = invited.GetProperty("id").GetGuid();
        var node = stack.Client("TT");
        Assert.Equal(HttpStatusCode.Unauthorized, (await node.PostAsJsonAsync("/auth/v1/login", new { email, password = NewPassword }, ct)).StatusCode);

        var mail = await PilotStack.WaitForAsync(() => sim.GetFromJsonAsync<JsonElement>($"/notifications/v1/messages?to={Uri.EscapeDataString(email)}", ct), m => m.GetArrayLength() > 0, "invitation e-mail");
        var code = mail[0].GetProperty("body").GetString()!.Split(' ').First(w => w.Length == 11 && w.EndsWith('.')).TrimEnd('.');
        Assert.Equal(HttpStatusCode.BadRequest, (await node.PostAsJsonAsync("/auth/v1/accept-invitation", new { email, code = "WRONGCODE2", password = NewPassword }, ct)).StatusCode);
        (await node.PostAsJsonAsync("/auth/v1/accept-invitation", new { email, code, password = NewPassword }, ct)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest, (await node.PostAsJsonAsync("/auth/v1/accept-invitation", new { email, code, password = NewPassword }, ct)).StatusCode);
        var newcomer = stack.Client("TT");
        PilotStack.UseToken(newcomer, await PilotStack.SignInAsync(newcomer, "/auth/v1/login", email, NewPassword));
        (await newcomer.GetAsync("/api/countries/TT/applications", ct)).EnsureSuccessStatusCode();

        // Role changes need a reason; nobody administers their own account.
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync($"/api/countries/TT/users/{id}/role", new { role = "supervisor", reason = "" }, ct)).StatusCode);
        var promoted = await (await admin.PostAsJsonAsync($"/api/countries/TT/users/{id}/role", new { role = "supervisor", reason = "Acting shift lead (synthetic)" }, ct)).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.Equal("supervisor", promoted.GetProperty("role").GetString());
        var self = users.EnumerateArray().Single(u => u.GetProperty("email").GetString() == "admin@tt.vnti.test").GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.PostAsJsonAsync($"/api/countries/TT/users/{self}/active", new { active = false, reason = "test" }, ct)).StatusCode);

        // Deactivation ends sign-in.
        (await admin.PostAsJsonAsync($"/api/countries/TT/users/{id}/active", new { active = false, reason = "Left the service (synthetic)" }, ct)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await node.PostAsJsonAsync("/auth/v1/login", new { email, password = NewPassword }, ct)).StatusCode);

        // Platform administrators manage platform staff on the home, never officers.
        var home = stack.Client("home");
        PilotStack.UseToken(home, await PilotStack.SignInAsync(home, "/auth/v1/platform/login", "admin@platform.vnti.test", PilotStack.Password));
        var platformUsers = await home.GetFromJsonAsync<JsonElement>("/api/platform/users", ct);
        Assert.All(platformUsers.EnumerateArray(), u => Assert.StartsWith("platform-", u.GetProperty("role").GetString(), StringComparison.Ordinal));
        Assert.Equal(HttpStatusCode.BadRequest, (await home.PostAsJsonAsync("/api/platform/users", new { email = "x@platform.vnti.test", displayName = "X", role = "officer" }, ct)).StatusCode);
        var reviewer = stack.Client("home");
        PilotStack.UseToken(reviewer, await PilotStack.SignInAsync(reviewer, "/auth/v1/platform/login", "reviewer@platform.vnti.test", PilotStack.Password));
        Assert.Equal(HttpStatusCode.Forbidden, (await reviewer.GetAsync("/api/platform/users", ct)).StatusCode);
    }
}
