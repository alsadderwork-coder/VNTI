using System.Net.Http.Json;
using System.Text.Json;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>ADR-089: a country that does not show the reason of a refusal does not send it to the hosting country either.</summary>
public sealed class RefusalReasonTests(PostgresFixture postgres)
{
    [Fact]
    public async Task A_country_can_keep_the_reason_of_a_refusal()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var home = stack.Client("home");
        var sim = stack.Client("simulators");
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");

        // JM switches it off (dual control).
        var admin = await TravellerFlow.SignedInAsync(stack, "JM", "admin@jm.vnti.test");
        var supervisorId = (await admin.GetFromJsonAsync<JsonElement>("/api/countries/JM/users", ct)).EnumerateArray().First(u => u.GetProperty("email").GetString() == "supervisor@jm.vnti.test").GetProperty("id").GetGuid();
        (await admin.PostAsJsonAsync($"/api/countries/JM/users/{supervisorId}/exceptions", new { permission = "settings.manage", grant = true, startsAt = (DateTimeOffset?)null, endsAt = (DateTimeOffset?)null, reason = "Second administrator for the test" }, ct)).EnsureSuccessStatusCode();
        var second = await TravellerFlow.SignedInAsync(stack, "JM", "supervisor@jm.vnti.test");
        var draft = await admin.PostAsJsonAsync("/api/countries/JM/settings", new { name = "No refusal reasons", body = new { applications = new { showRefusalReason = false } } }, ct);
        Assert.True(draft.IsSuccessStatusCode, await draft.Content.ReadAsStringAsync(ct));
        var settingsId = (await draft.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("id").GetGuid();
        (await admin.PostAsync($"/api/countries/JM/settings/{settingsId}/submit", null, ct)).EnsureSuccessStatusCode();
        (await second.PostAsync($"/api/countries/JM/settings/{settingsId}/activate", null, ct)).EnsureSuccessStatusCode();

        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, sim, $"reason-{Guid.NewGuid():N}@example.test", ct));
        await TravellerFlow.ActivateProfileAsync(home, "Rana", "Watchlisted", $"RR{Random.Shared.Next(1000000, 9999999)}", ct);
        await TravellerFlow.ApplyAndPayAsync(home, sim, ["JM"], ct);

        var officer = await TravellerFlow.SignedInAsync(stack, "JM", "officer@jm.vnti.test");
        var queue = await PilotStack.WaitForAsync(() => officer.GetFromJsonAsync<JsonElement>("/api/countries/JM/applications?status=UnderReview", ct), q => q.GetArrayLength() == 1, "JM queue");
        var id = queue[0].GetProperty("id").GetGuid();
        (await officer.PostAsync($"/api/countries/JM/applications/{id}/claim", null, ct)).EnsureSuccessStatusCode();
        Assert.False((await officer.GetFromJsonAsync<JsonElement>($"/api/countries/JM/applications/{id}", ct)).GetProperty("refusalReasonShown").GetBoolean());
        (await officer.PostAsJsonAsync($"/api/countries/JM/applications/{id}/decision", new { outcome = "Refuse", reasonCode = "documents-insufficient", reasonText = "Synthetic.", travellerNote = "You may apply again." }, ct)).EnsureSuccessStatusCode();
        await TravellerFlow.WaitForStatusAsync(home, "JM", "Refused", ct);

        var refused = (await home.GetFromJsonAsync<JsonElement>("/api/traveller/applications", ct)).EnumerateArray().Single(d => d.GetProperty("destination").GetString() == "JM");
        Assert.Equal((JsonValueKind.Null, JsonValueKind.Null), (refused.GetProperty("decisionReason").ValueKind, refused.GetProperty("decisionReasonLabel").ValueKind));
        Assert.DoesNotContain("documents-insufficient", refused.GetRawText(), StringComparison.Ordinal);
        Assert.Equal("You may apply again.", refused.GetProperty("decisionNote").GetString());
        // The country itself keeps it.
        Assert.Equal("documents-insufficient", (await officer.GetFromJsonAsync<JsonElement>($"/api/countries/JM/applications/{id}", ct)).GetProperty("decision").GetProperty("reasonCode").GetString());
    }
}
