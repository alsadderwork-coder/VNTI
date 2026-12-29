using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Vnti.Api.Common;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// ADR-007 and FR-PAY-012: a destination places business activities in its workflow. Chip and
/// identity checks run in one parallel branch while screening, SLTD and a wait for a country event run
/// in another; assessment starts only after both branches join. An officer signals the event; when no
/// one does, the wait times out (aged in the database, then the job pass runs). ADR-074 as amended
/// (22 December 2026): a destination takes no fee, so its workflow has no payment step.
/// </summary>
public sealed class WorkflowActivityTests(PostgresFixture postgres)
{
    private static readonly JsonArray Steps = JsonNode.Parse("""
        [
          { "id": "checks", "type": "parallel", "branches": ["chip", "screen"], "join": "assess" },
          { "id": "chip", "type": "activity", "activity": "chipVerification", "next": "identity" },
          { "id": "identity", "type": "activity", "activity": "identityEvidence", "next": "assess" },
          { "id": "screen", "type": "activity", "activity": "screening", "next": "sltd" },
          { "id": "sltd", "type": "activity", "activity": "sltd", "next": "liaison" },
          { "id": "liaison", "type": "waitForEvent", "event": "liaisonCleared", "timeoutMinutes": 1440, "onTimeout": "assess", "next": "assess" },
          { "id": "assess", "type": "policy", "next": "review" },
          { "id": "review", "type": "humanTask", "role": "officer", "next": "end" },
          { "id": "end", "type": "end" }
        ]
        """)!.AsArray();

    [Fact]
    public async Task Activities_run_in_parallel_and_wait_for_an_event_before_assessment()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var home = stack.Client("home");
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");

        // The supervisor publishes a version with this workflow; a second supervisor approves it.
        var supervisor = await TravellerFlow.SignedInAsync(stack, "JM", "supervisor@jm.vnti.test");
        var current = (await supervisor.GetFromJsonAsync<JsonElement>("/api/countries/JM/products", ct)).EnumerateArray().First(p => p.GetProperty("status").GetString() == "Published");
        var definition = JsonNode.Parse(current.GetProperty("definitionJson").GetString()!)!.AsObject();
        definition["workflow"] = new JsonObject { ["steps"] = Steps.DeepClone() };
        definition["rules"]!.AsArray().Add(JsonNode.Parse("""{ "id": "chip-activity", "dimension": "Identity", "kind": "activityPassed", "check": "chipVerification" }"""));
        var created = await supervisor.PostAsJsonAsync("/api/countries/JM/products", new { productCode = current.GetProperty("productCode").GetString(), name = "JM visit (workflow activities)", definition }, ct);
        Assert.True(created.IsSuccessStatusCode, await created.Content.ReadAsStringAsync(ct));
        var draftId = (await created.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("id").GetGuid();
        (await supervisor.PostAsJsonAsync($"/api/countries/JM/products/{draftId}/publish", new { changeNote = "Integration test change" }, ct)).EnsureSuccessStatusCode();
        var second = await TravellerFlow.SignedInAsync(stack, "JM", "supervisor2@jm.vnti.test");
        (await second.PostAsync($"/api/countries/JM/products/{draftId}/approve", null, ct)).EnsureSuccessStatusCode();
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.EnumerateArray().Any(p => p.GetProperty("name").GetString() == "JM visit (workflow activities)"), "new version in catalogue");

        var officer = await TravellerFlow.SignedInAsync(stack, "JM", "officer@jm.vnti.test");

        // First traveller: an officer signals the country event.
        await SubmitAsync(stack, $"wf-a-{Guid.NewGuid():N}@example.test", "WFACT00001", ct);
        var caseId = await WaitingCaseAsync(officer, 1, ct);
        var detail = await officer.GetFromJsonAsync<JsonElement>($"/api/countries/JM/applications/{caseId}", ct);
        Assert.Equal("InAssessment", detail.GetProperty("summary").GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, detail.GetProperty("payment").ValueKind);
        var checks = detail.GetProperty("checks").EnumerateArray().ToDictionary(c => c.GetProperty("checkKind").GetString()!, c => c.GetProperty("resultCode").GetString());
        Assert.Equal("passed", checks["chipVerification"]);
        Assert.Equal("passed", checks["identityEvidence"]);
        Assert.Equal("clear", checks["screening"]);

        Assert.Equal(HttpStatusCode.Forbidden, (await officer.PostAsJsonAsync($"/api/countries/JM/applications/{caseId}/workflow/events", new { @event = "paymentConfirmed" }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await officer.PostAsJsonAsync($"/api/countries/JM/applications/{caseId}/workflow/events", new { @event = "somethingElse" }, ct)).StatusCode);
        // ADR-085: a case with no open task is claimed like any other; the claim is not offered in the queue.
        var unclaimed = await officer.PostAsJsonAsync($"/api/countries/JM/applications/{caseId}/workflow/events", new { @event = "liaisonCleared" }, ct);
        Assert.Contains("claim-first", await unclaimed.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
        Assert.True(detail.GetProperty("claimable").GetBoolean());
        (await officer.PostAsync($"/api/countries/JM/applications/{caseId}/claim", null, ct)).EnsureSuccessStatusCode();
        Assert.Equal(1, (await officer.GetFromJsonAsync<JsonElement>("/api/countries/JM/applications?view=mine", ct)).GetArrayLength());
        (await officer.PostAsJsonAsync($"/api/countries/JM/applications/{caseId}/release", new { }, ct)).EnsureSuccessStatusCode();
        Assert.Equal(0, (await officer.GetFromJsonAsync<JsonElement>("/api/countries/JM/applications?view=unclaimed", ct)).GetArrayLength());
        (await officer.PostAsync($"/api/countries/JM/applications/{caseId}/claim", null, ct)).EnsureSuccessStatusCode();
        // Looking at a claimed case never fails because something else changes it at that moment, here the other looks.
        var looks = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => officer.GetAsync($"/api/countries/JM/applications/{caseId}", ct)));
        Assert.All(looks, look => Assert.Equal(HttpStatusCode.OK, look.StatusCode));
        (await officer.PostAsJsonAsync($"/api/countries/JM/applications/{caseId}/workflow/events", new { @event = "liaisonCleared" }, ct)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await officer.PostAsJsonAsync($"/api/countries/JM/applications/{caseId}/workflow/events", new { @event = "liaisonCleared" }, ct)).StatusCode);

        // The branches have joined: the run goes on to assessment and human review.
        detail = await PilotStack.WaitForAsync(() => officer.GetFromJsonAsync<JsonElement>($"/api/countries/JM/applications/{caseId}", ct), d => d.GetProperty("summary").GetProperty("status").GetString() == "UnderReview", "under review");
        Assert.Equal(JsonValueKind.Null, detail.GetProperty("payment").ValueKind);
        Assert.Contains(detail.GetProperty("findings").EnumerateArray(), f => f.GetProperty("ruleId").GetString() == "chip-activity" && f.GetProperty("outcome").GetString() == "Satisfied");
        var log = detail.GetProperty("workflowLog").EnumerateArray().Select(l => $"{l.GetProperty("stepId").GetString()}:{l.GetProperty("outcome").GetString()}").ToList();
        Assert.Contains("checks:started", log);
        Assert.Contains("liaison:received", log);
        Assert.Contains("checks:joined", log);
        Assert.Empty(detail.GetProperty("waits").EnumerateArray());

        // Second traveller: nobody signals, and the wait times out after its deadline.
        await SubmitAsync(stack, $"wf-b-{Guid.NewGuid():N}@example.test", "WFACT00002", ct);
        var secondCase = await WaitingCaseAsync(officer, 2, ct);
        await ExecuteAsync(stack, "JM", "UPDATE workflow_wait SET due_at = now() - interval '1 minute' WHERE status = 'Open' AND event_name = 'liaisonCleared'", ct);
        await stack.Nodes["JM"].Services.GetRequiredService<NodeJobsWorker>().RunOnceAsync(ct);
        detail = await PilotStack.WaitForAsync(() => officer.GetFromJsonAsync<JsonElement>($"/api/countries/JM/applications/{secondCase}", ct), d => d.GetProperty("summary").GetProperty("status").GetString() == "UnderReview", "second case under review");
        Assert.Contains(detail.GetProperty("workflowLog").EnumerateArray(), l => l.GetProperty("stepId").GetString() == "liaison" && l.GetProperty("outcome").GetString() == "timed out");
    }

    private static async Task<HttpClient> SubmitAsync(PilotStack stack, string email, string passport, CancellationToken ct)
    {
        var home = stack.Client("home");
        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, stack.Client("simulators"), email, ct));
        await TravellerFlow.ActivateProfileAsync(home, "Rana", $"Flow{Guid.NewGuid():N}"[..12], passport, ct);
        (await home.PostAsJsonAsync("/api/traveller/submissions", new
        {
            consentGiven = true,
            items = new[] { new { destination = "JM", productCode = "JM-PRECLEARANCE", expedited = false, answers = TravellerFlow.Answers } },
        }, ct)).EnsureSuccessStatusCode();
        return home;
    }

    /// <summary>The newest case once its run waits for the country event.</summary>
    private static async Task<Guid> WaitingCaseAsync(HttpClient officer, int count, CancellationToken ct)
    {
        var queue = await PilotStack.WaitForAsync(() => officer.GetFromJsonAsync<JsonElement>("/api/countries/JM/applications?status=InAssessment", ct), q => q.GetArrayLength() >= 1, "case in assessment");
        var id = queue.EnumerateArray().OrderByDescending(c => c.GetProperty("receivedAt").GetDateTimeOffset()).First().GetProperty("id").GetGuid();
        await PilotStack.WaitForAsync(
            () => officer.GetFromJsonAsync<JsonElement>($"/api/countries/JM/applications/{id}", ct),
            d => d.GetProperty("waits").EnumerateArray().Any(w => w.GetProperty("eventName").GetString() == "liaisonCleared"),
            $"case {count} waiting for liaisonCleared");
        return id;
    }

    private static async Task ExecuteAsync(PilotStack stack, string node, string sql, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(stack.NodeDatabases[node]);
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(ct);
    }
}
