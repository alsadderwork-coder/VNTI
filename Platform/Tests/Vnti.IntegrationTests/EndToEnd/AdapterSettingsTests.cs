using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// FR-ADM-001 under dual control: the country administrator proposes switching screening off, cannot
/// approve it alone, and a supervisor applies it. The provider is then not called, the workflow records
/// screening as unavailable (never as clear) and a human decides. Switching it back on works the same way.
/// </summary>
public sealed class AdapterSettingsTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Adapter_settings_change_from_the_portal_only_with_a_second_approver()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var home = stack.Client("home");
        var sim = stack.Client("simulators");
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");

        var admin = await TravellerFlow.SignedInAsync(stack, "JM", "admin@jm.vnti.test");
        var supervisor = await TravellerFlow.SignedInAsync(stack, "JM", "supervisor@jm.vnti.test");
        var officer = await TravellerFlow.SignedInAsync(stack, "JM", "officer@jm.vnti.test");
        Assert.Equal(HttpStatusCode.Forbidden, (await officer.GetAsync("/api/countries/JM/integrations/settings", ct)).StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/countries/JM/integrations/screening/settings", new { enabled = false, timeoutSeconds = 0, reason = "Provider incident" }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsJsonAsync("/api/countries/JM/integrations/movement-feeds/settings", new { enabled = false, timeoutSeconds = 10, reason = "Inbound feeds are not switched here" }, ct)).StatusCode);
        var proposed = await (await admin.PostAsJsonAsync("/api/countries/JM/integrations/screening/settings", new { enabled = false, timeoutSeconds = 10, reason = "Provider incident (synthetic)" }, ct)).Content.ReadFromJsonAsync<JsonElement>(ct);
        var changeId = proposed.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync("/api/countries/JM/integrations/screening/settings", new { enabled = false, timeoutSeconds = 12, reason = "Second try" }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.PostAsJsonAsync($"/api/countries/JM/integrations/settings/{changeId}/decide", new { approve = true, note = (string?)null }, ct)).StatusCode);
        (await supervisor.PostAsJsonAsync($"/api/countries/JM/integrations/settings/{changeId}/decide", new { approve = true, note = "Confirmed with the provider" }, ct)).EnsureSuccessStatusCode();

        var screening = (await admin.GetFromJsonAsync<JsonElement>("/api/countries/JM/integrations/settings", ct)).EnumerateArray().Single(a => a.GetProperty("declaration").GetProperty("id").GetString() == "screening");
        Assert.False(screening.GetProperty("enabled").GetBoolean());
        Assert.True(screening.GetProperty("overridden").GetBoolean());
        Assert.Equal(JsonValueKind.Null, screening.GetProperty("pending").ValueKind);

        // An application now: screening is not called and reads as unavailable; a human decides.
        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, sim, $"adapters-{Guid.NewGuid():N}@example.test", ct));
        await TravellerFlow.ActivateProfileAsync(home, "Nour", $"Adapter{Guid.NewGuid():N}"[..14], "ADAPTER001", ct);
        await TravellerFlow.ApplyAndPayAsync(home, sim, ["JM"], ct);
        var queue = await PilotStack.WaitForAsync(() => supervisor.GetFromJsonAsync<JsonElement>("/api/countries/JM/applications?status=UnderReview", ct), q => q.GetArrayLength() == 1, "JM queue");
        var detail = await supervisor.GetFromJsonAsync<JsonElement>($"/api/countries/JM/applications/{queue[0].GetProperty("id").GetGuid()}", ct);
        var check = detail.GetProperty("checks").EnumerateArray().Single(c => c.GetProperty("checkKind").GetString() == "screening");
        Assert.Equal("Unavailable", check.GetProperty("status").GetString());
        Assert.Contains(detail.GetProperty("findings").EnumerateArray(), f => f.GetProperty("ruleId").GetString() == "screening" && f.GetProperty("outcome").GetString() == "Unknown");

        // Back on, again with two people.
        var back = await (await supervisor.PostAsJsonAsync("/api/countries/JM/integrations/screening/settings", new { enabled = true, timeoutSeconds = 15, reason = "Provider restored (synthetic)" }, ct)).Content.ReadFromJsonAsync<JsonElement>(ct);
        (await admin.PostAsJsonAsync($"/api/countries/JM/integrations/settings/{back.GetProperty("id").GetGuid()}/decide", new { approve = true, note = (string?)null }, ct)).EnsureSuccessStatusCode();
        screening = (await admin.GetFromJsonAsync<JsonElement>("/api/countries/JM/integrations/settings", ct)).EnumerateArray().Single(a => a.GetProperty("declaration").GetProperty("id").GetString() == "screening");
        Assert.True(screening.GetProperty("enabled").GetBoolean());
        Assert.Equal(15, screening.GetProperty("timeoutSeconds").GetInt32());
        Assert.Equal(["Applied", "Superseded"], screening.GetProperty("history").EnumerateArray().Select(h => h.GetProperty("status").GetString()).ToArray());
    }
}
