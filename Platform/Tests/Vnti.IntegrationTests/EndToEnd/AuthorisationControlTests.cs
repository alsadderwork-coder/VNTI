using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Vnti.Api.Common;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// Officer portal plan items 20 to 24 (BRD-002): the traveller sees Suspended apart from Revoked; reasons come from the
/// country lookup; a suspension may end by itself; an officer's revocation waits for a supervisor (ADR-094); the list searches exactly and
/// shows the traveller's name and passport. Synthetic data only.
/// </summary>
public sealed class AuthorisationControlTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Suspension_ends_by_itself_and_an_officers_revocation_waits_for_a_supervisor()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var home = stack.Client("home-tt");
        var sim = stack.Client("simulators");
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");
        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, sim, $"auth-{Guid.NewGuid():N}@example.test", ct));
        var surname = $"Control{Guid.NewGuid():N}"[..14];
        var passport = $"AC{Random.Shared.Next(1000000, 9999999)}";
        await TravellerFlow.ActivateProfileAsync(home, "Rana", surname, passport, ct);
        await TravellerFlow.ApplyAndPayAsync(home, sim, ["TT"], ct);
        await TravellerFlow.WaitForStatusAsync(home, "TT", "Granted", ct);

        var supervisor = await TravellerFlow.SignedInAsync(stack, "TT", "supervisor@tt.vnti.test");
        var second = await TravellerFlow.SignedInAsync(stack, "TT", "supervisor2@tt.vnti.test");

        // Item 24: exact search by passport or name; the row carries the traveller's name and passport.
        var found = await supervisor.GetFromJsonAsync<JsonElement>($"/api/countries/TT/authorisations?passport={passport}", ct);
        var row = Assert.Single(found.EnumerateArray());
        Assert.Equal(passport, row.GetProperty("passportNumber").GetString());
        Assert.Contains(surname.ToUpperInvariant(), row.GetProperty("travellerName").GetString()!.ToUpperInvariant(), StringComparison.Ordinal);
        Assert.Single((await supervisor.GetFromJsonAsync<JsonElement>($"/api/countries/TT/authorisations?name={surname}", ct)).EnumerateArray());
        Assert.Empty((await supervisor.GetFromJsonAsync<JsonElement>($"/api/countries/TT/authorisations?passport={passport[..5]}", ct)).EnumerateArray());
        var id = row.GetProperty("id").GetGuid();
        var path = $"/api/countries/TT/authorisations/{id}";

        // Item 22: the reason comes from the lookup and must suit the action.
        var reasons = await supervisor.GetFromJsonAsync<JsonElement>("/api/countries/TT/authorisations/reasons", ct);
        Assert.Contains(reasons.EnumerateArray(), r => r.GetProperty("code").GetString() == "new-information");
        var wrongReason = await supervisor.PostAsJsonAsync($"{path}/status", new { status = "Suspended", reasonCode = "issue-resolved" }, ct);
        Assert.Equal(HttpStatusCode.BadRequest, wrongReason.StatusCode);
        Assert.Contains("reason-not-for-action", await wrongReason.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
        var noReason = await supervisor.PostAsJsonAsync($"{path}/status", new { status = "Suspended", reasonCode = "made-up" }, ct);
        Assert.Equal(HttpStatusCode.BadRequest, noReason.StatusCode);

        // Items 20 and 23: suspended until a day; the traveller sees Suspended, not Revoked.
        var until = DateTime.UtcNow.Date.AddDays(3).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        (await supervisor.PostAsJsonAsync($"{path}/status", new { status = "Suspended", reasonCode = "new-information", note = "Synthetic liaison check.", suspendedUntil = until }, ct)).EnsureSuccessStatusCode();
        var suspended = (await TravellerFlow.WaitForStatusAsync(home, "TT", "Suspended", ct)).Single();
        Assert.Equal(JsonValueKind.Null, suspended.GetProperty("walletOffer").ValueKind);
        row = (await supervisor.GetFromJsonAsync<JsonElement>($"/api/countries/TT/authorisations?status=Suspended&passport={passport}", ct)).EnumerateArray().Single();
        Assert.Equal("new-information", row.GetProperty("statusReasonCode").GetString());
        Assert.Equal("Synthetic liaison check.", row.GetProperty("statusNote").GetString());
        Assert.Equal(JsonValueKind.String, row.GetProperty("suspendedUntil").ValueKind);

        // The day is over: the scheduler reinstates and the traveller is told.
        await ExecuteAsync(stack, "TT", "UPDATE authorisation SET suspended_until = now() - interval '1 minute' WHERE status = 'Suspended'", ct);
        await stack.Nodes["TT"].Services.GetRequiredService<NodeJobsWorker>().RunOnceAsync(ct);
        await TravellerFlow.WaitForStatusAsync(home, "TT", "Granted", ct);
        row = (await supervisor.GetFromJsonAsync<JsonElement>($"/api/countries/TT/authorisations?passport={passport}", ct)).EnumerateArray().Single();
        Assert.Equal("Active", row.GetProperty("status").GetString());
        Assert.Equal("suspension-ended", row.GetProperty("statusReasonCode").GetString());

        // ADR-094: an officer suspends at once, may not reinstate, and an officer's revocation waits for a supervisor.
        var officer = await TravellerFlow.SignedInAsync(stack, "TT", "officer@tt.vnti.test");
        Assert.Equal(HttpStatusCode.OK, (await officer.PostAsJsonAsync($"{path}/status", new { status = "Suspended", reasonCode = "new-information" }, ct)).StatusCode);
        await TravellerFlow.WaitForStatusAsync(home, "TT", "Suspended", ct);
        Assert.Equal(HttpStatusCode.Forbidden, (await officer.PostAsJsonAsync($"{path}/status", new { status = "Active", reasonCode = "issue-resolved" }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await supervisor.PostAsJsonAsync($"{path}/status", new { status = "Active", reasonCode = "issue-resolved" }, ct)).StatusCode);
        await TravellerFlow.WaitForStatusAsync(home, "TT", "Granted", ct);

        var requested = await officer.PostAsJsonAsync($"{path}/status", new { status = "Revoked", reasonCode = "conditions-breached" }, ct);
        Assert.Equal(HttpStatusCode.Accepted, requested.StatusCode);
        row = (await supervisor.GetFromJsonAsync<JsonElement>("/api/countries/TT/authorisations?pending=true", ct)).EnumerateArray().Single();
        Assert.Equal("Active", row.GetProperty("status").GetString());
        var caseId = row.GetProperty("applicationId").GetGuid();
        async Task<JsonElement> ActionsAsync(HttpClient who) => (await who.GetFromJsonAsync<JsonElement>($"/api/countries/TT/applications/{caseId}", ct)).GetProperty("approvalActions");
        Assert.Equal("conditions-breached", (await ActionsAsync(supervisor)).GetProperty("pending").GetProperty("reasonCode").GetString());
        Assert.True((await ActionsAsync(supervisor)).GetProperty("canApprove").GetBoolean());
        Assert.False((await ActionsAsync(officer)).GetProperty("canApprove").GetBoolean());
        Assert.Equal(HttpStatusCode.Conflict, (await supervisor.PostAsJsonAsync($"{path}/status", new { status = "Revoked", reasonCode = "conditions-breached" }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await officer.PostAsync($"{path}/request/approve", null, ct)).StatusCode);
        Assert.Single((await TravellerFlow.WaitForStatusAsync(home, "TT", "Granted", ct))); // nothing reached the traveller

        // Declined, then asked again and approved by a supervisor.
        (await second.PostAsJsonAsync($"{path}/request/cancel", new { note = "Not enough evidence yet." }, ct)).EnsureSuccessStatusCode();
        Assert.Empty((await supervisor.GetFromJsonAsync<JsonElement>("/api/countries/TT/authorisations?pending=true", ct)).EnumerateArray());
        Assert.Equal(HttpStatusCode.Accepted, (await officer.PostAsJsonAsync($"{path}/status", new { status = "Revoked", reasonCode = "conditions-breached", note = "Confirmed by liaison." }, ct)).StatusCode);
        (await second.PostAsync($"{path}/request/approve", null, ct)).EnsureSuccessStatusCode();
        await TravellerFlow.WaitForStatusAsync(home, "TT", "Revoked", ct);
        row = (await supervisor.GetFromJsonAsync<JsonElement>($"/api/countries/TT/authorisations?passport={passport}", ct)).EnumerateArray().Single();
        Assert.Equal("Revoked", row.GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await supervisor.PostAsJsonAsync($"{path}/status", new { status = "Active", reasonCode = "issue-resolved" }, ct)).StatusCode);
        Assert.Empty((await ActionsAsync(supervisor)).GetProperty("actions").EnumerateArray());
    }

    private static async Task ExecuteAsync(PilotStack stack, string node, string sql, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(stack.NodeDatabases[node]);
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(ct);
    }
}
