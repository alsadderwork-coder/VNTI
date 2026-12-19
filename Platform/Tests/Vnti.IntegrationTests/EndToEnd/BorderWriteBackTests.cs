using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Vnti.Api.Common;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// FR-INT-002 and FR-INT-007: a grant is written back to the simulated national border system; a status
/// change while the border system is down shows as failing on the case and in integration health, and
/// the job pass delivers it once the border system is back. Only the latest revision is kept there.
/// </summary>
public sealed class BorderWriteBackTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Authorisations_reach_the_border_system_and_failures_are_visible_and_retried()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var home = stack.Client("home");
        var sim = stack.Client("simulators");
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");

        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, sim, $"border-{Guid.NewGuid():N}@example.test", ct));
        await TravellerFlow.ActivateProfileAsync(home, "Lina", $"Border{Guid.NewGuid():N}"[..14], "BORDER0001", ct);
        await TravellerFlow.ApplyAndPayAsync(home, sim, ["JM"], ct);

        var supervisor = await TravellerFlow.SignedInAsync(stack, "JM", "supervisor@jm.vnti.test");
        var queue = await PilotStack.WaitForAsync(() => supervisor.GetFromJsonAsync<JsonElement>("/api/countries/JM/applications?status=UnderReview", ct), q => q.GetArrayLength() == 1, "JM queue");
        var caseId = queue[0].GetProperty("id").GetGuid();
        (await supervisor.PostAsync($"/api/countries/JM/applications/{caseId}/claim", null, ct)).EnsureSuccessStatusCode();
        (await supervisor.PostAsJsonAsync($"/api/countries/JM/applications/{caseId}/decision", new { outcome = "Grant", reasonCode = "criteria-met", reasonText = (string?)null }, ct)).EnsureSuccessStatusCode();

        // The grant reaches the border system: document, validity and permitted stay, no name.
        var detail = await PilotStack.WaitForAsync(() => supervisor.GetFromJsonAsync<JsonElement>($"/api/countries/JM/applications/{caseId}", ct), d => Border(d).GetProperty("state").GetString() == "Synced", "grant written back");
        var authorisation = detail.GetProperty("authorisation");
        var number = authorisation.GetProperty("authorisationNumber").GetString()!;
        var record = await sim.GetFromJsonAsync<JsonElement>($"/border/v1/authorisations/{number}", ct);
        Assert.Equal(1, record.GetProperty("revision").GetInt32());
        Assert.Equal("Active", record.GetProperty("status").GetString());
        Assert.Equal("BORDER0001", record.GetProperty("documentNumber").GetString());
        Assert.Equal(90, record.GetProperty("maxStayDays").GetInt32());
        Assert.False(record.TryGetProperty("surname", out _));

        // The border system goes down; a suspension cannot be delivered and the case shows it failing.
        (await sim.PostAsync("/outages/border", null, ct)).EnsureSuccessStatusCode();
        var authorisationId = authorisation.GetProperty("id").GetGuid();
        (await supervisor.PostAsJsonAsync($"/api/countries/JM/authorisations/{authorisationId}/status", new { status = "Suspended", reasonCode = "security-concern", note = "Pending a liaison check." }, ct)).EnsureSuccessStatusCode();
        detail = await PilotStack.WaitForAsync(() => supervisor.GetFromJsonAsync<JsonElement>($"/api/countries/JM/applications/{caseId}", ct), d => Border(d).GetProperty("state").GetString() == "Failing", "write-back failing");
        Assert.Equal(2, Border(detail).GetProperty("revision").GetInt32());
        Assert.Equal(1, Border(detail).GetProperty("syncedRevision").GetInt32());
        Assert.Equal("Active", (await sim.GetFromJsonAsync<JsonElement>($"/border/v1/authorisations/{number}", ct)).GetProperty("status").GetString());

        var health = (await supervisor.GetFromJsonAsync<JsonElement>("/api/countries/JM/integrations/health", ct)).EnumerateArray().ToDictionary(h => h.GetProperty("adapterId").GetString()!);
        Assert.NotEqual("Up", health["border-system"].GetProperty("state").GetString());
        Assert.True(health["border-system"].GetProperty("failed24h").GetInt32() >= 1);
        Assert.True(health["screening"].GetProperty("state").GetString() == "Up", health["screening"].ToString());

        // Back up: the next due attempt in the job pass delivers the latest revision.
        (await sim.PostAsync("/outages/border", null, ct)).EnsureSuccessStatusCode();
        await using (var connection = new NpgsqlConnection(stack.NodeDatabases["JM"]))
        {
            await connection.OpenAsync(ct);
            await using var command = new NpgsqlCommand("UPDATE authorisation SET border_sync_due_at = now() - interval '1 minute' WHERE border_sync_due_at IS NOT NULL", connection);
            await command.ExecuteNonQueryAsync(ct);
        }

        await stack.Nodes["JM"].Services.GetRequiredService<NodeJobsWorker>().RunOnceAsync(ct);
        detail = await supervisor.GetFromJsonAsync<JsonElement>($"/api/countries/JM/applications/{caseId}", ct);
        Assert.Equal("Synced", Border(detail).GetProperty("state").GetString());
        record = await sim.GetFromJsonAsync<JsonElement>($"/border/v1/authorisations/{number}", ct);
        Assert.Equal(2, record.GetProperty("revision").GetInt32());
        Assert.Equal("Suspended", record.GetProperty("status").GetString());
    }

    private static JsonElement Border(JsonElement detail) =>
        detail.GetProperty("authorisation") is { ValueKind: JsonValueKind.Object } a ? a.GetProperty("border") : default;
}
