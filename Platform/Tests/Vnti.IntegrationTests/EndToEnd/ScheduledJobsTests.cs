using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Vnti.Api.Common;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// Timed work of a node: an unanswered request for information expires back to the officer, a
/// re-screening finds a new watchlist entry and opens a review without touching the authorisation
/// (FR-SEC-010), and an authorisation past its validity expires. Data is aged in the database and the
/// job pass is run directly, so the test does not wait for real time.
/// </summary>
public sealed class ScheduledJobsTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Information_requests_expire_rescreening_opens_a_review_and_authorisations_expire()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var home = stack.Client("home");
        var sim = stack.Client("simulators");
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");

        var surname = $"Later{Guid.NewGuid():N}"[..14];
        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, sim, $"jobs-{Guid.NewGuid():N}@example.test", ct));
        await TravellerFlow.ActivateProfileAsync(home, "Sami", surname, "JOBS000001", ct);
        await TravellerFlow.ApplyAndPayAsync(home, sim, ["JM"], ct);

        var officer = await TravellerFlow.SignedInAsync(stack, "JM", "officer@jm.vnti.test");
        var queue = await PilotStack.WaitForAsync(() => officer.GetFromJsonAsync<JsonElement>("/api/countries/JM/applications?status=UnderReview", ct), q => q.GetArrayLength() == 1, "JM queue");
        var caseId = queue[0].GetProperty("id").GetGuid();
        (await officer.PostAsync($"/api/countries/JM/applications/{caseId}/claim", null, ct)).EnsureSuccessStatusCode();
        (await officer.PostAsJsonAsync($"/api/countries/JM/applications/{caseId}/information-requests", new { question = "Return ticket?", respondWithinDays = 3 }, ct)).EnsureSuccessStatusCode();
        await TravellerFlow.WaitForStatusAsync(home, "JM", "InformationRequested", ct);

        // The deadline passes without an answer: the case returns to the officer.
        await ExecuteAsync(stack, "JM", "UPDATE information_request SET respond_by = now() - interval '1 hour'", ct);
        var jobs = stack.Nodes["JM"].Services.GetRequiredService<NodeJobsWorker>();
        await jobs.RunOnceAsync(ct);
        var detail = await officer.GetFromJsonAsync<JsonElement>($"/api/countries/JM/applications/{caseId}", ct);
        Assert.Equal("UnderReview", detail.GetProperty("summary").GetProperty("status").GetString());
        Assert.Equal("Expired", detail.GetProperty("informationRequests")[0].GetProperty("status").GetString());

        (await officer.PostAsync($"/api/countries/JM/applications/{caseId}/claim", null, ct)).EnsureSuccessStatusCode();
        (await officer.PostAsJsonAsync($"/api/countries/JM/applications/{caseId}/decision", new { outcome = "Grant", reasonCode = "criteria-met", reasonText = (string?)null }, ct)).EnsureSuccessStatusCode();
        await TravellerFlow.WaitForStatusAsync(home, "JM", "Granted", ct);

        // The traveller is later added to the national watchlist; the 30-day re-screening is due.
        (await sim.PostAsJsonAsync("/screening/v1/watchlist", new { surname }, ct)).EnsureSuccessStatusCode();
        await ExecuteAsync(stack, "JM", "SET session_replication_role = replica; UPDATE external_check SET completed_at = now() - interval '31 days' WHERE check_kind = 'screening'; SET session_replication_role = origin", ct);
        await jobs.RunOnceAsync(ct);
        detail = await officer.GetFromJsonAsync<JsonElement>($"/api/countries/JM/applications/{caseId}", ct);
        Assert.Equal("Active", detail.GetProperty("authorisation").GetProperty("status").GetString());
        var hit = detail.GetProperty("screeningHits").EnumerateArray().Single(h => h.GetProperty("status").GetString() == "Unresolved");
        Assert.Equal("jm-screening/JCF-WATCHLIST", hit.GetProperty("source").GetString());
        Assert.NotEqual(JsonValueKind.Null, detail.GetProperty("summary").GetProperty("openTaskId").ValueKind);

        // Running again finds nothing new and opens nothing more.
        await ExecuteAsync(stack, "JM", "SET session_replication_role = replica; UPDATE external_check SET completed_at = now() - interval '31 days' WHERE check_kind = 'screening'; SET session_replication_role = origin", ct);
        await jobs.RunOnceAsync(ct);
        detail = await officer.GetFromJsonAsync<JsonElement>($"/api/countries/JM/applications/{caseId}", ct);
        Assert.Single(detail.GetProperty("screeningHits").EnumerateArray(), h => h.GetProperty("status").GetString() == "Unresolved");

        // ADR-085: a supervisor needs the claim too.
        var supervisor = await TravellerFlow.SignedInAsync(stack, "JM", "supervisor@jm.vnti.test");
        var unclaimed = await supervisor.PostAsJsonAsync($"/api/countries/JM/applications/{caseId}/screening-hits/{hit.GetProperty("id").GetGuid()}/resolve", new { resolution = "FalsePositive", reason = "unclaimed" }, ct);
        Assert.Contains("claim-first", await unclaimed.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);

        // The officer resolves the hit; the review closes and the authorisation stays as it was.
        (await officer.PostAsync($"/api/countries/JM/applications/{caseId}/claim", null, ct)).EnsureSuccessStatusCode();
        (await officer.PostAsJsonAsync($"/api/countries/JM/applications/{caseId}/screening-hits/{hit.GetProperty("id").GetGuid()}/resolve", new { resolution = "FalsePositive", reason = "Different date of birth on the source record." }, ct)).EnsureSuccessStatusCode();
        detail = await officer.GetFromJsonAsync<JsonElement>($"/api/countries/JM/applications/{caseId}", ct);
        Assert.Equal(JsonValueKind.Null, detail.GetProperty("summary").GetProperty("openTaskId").ValueKind);

        // The validity period ends.
        await ExecuteAsync(stack, "JM", "UPDATE authorisation SET valid_from = now() - interval '2 days', valid_until = now() - interval '1 minute'", ct);
        await jobs.RunOnceAsync(ct);
        await TravellerFlow.WaitForStatusAsync(home, "JM", "Expired", ct);
    }

    private static async Task ExecuteAsync(PilotStack stack, string node, string sql, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(stack.NodeDatabases[node]);
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(ct);
    }
}
