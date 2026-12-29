using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// ADR-045, AMAN workflow parity: version list, new version, clone, classifications, stop offering a product (the
/// home hides it), archive and restore, package export with preview and import as drafts; and on a running case the
/// allowed actions, a return to an earlier step and a termination into manual review.
/// </summary>
public sealed class WorkflowLibraryTests(PostgresFixture postgres)
{
    private static readonly string[] Classes = ["visitor", "pilot"];

    [Fact]
    public async Task Library_lifecycle_and_packages_work_under_dual_control()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var home = stack.Client("home");
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");
        var supervisor = await TravellerFlow.SignedInAsync(stack, "JM", "supervisor@jm.vnti.test");

        var library = await supervisor.GetFromJsonAsync<JsonElement>("/api/countries/JM/workflow/library/product", ct);
        var entry = library.EnumerateArray().First(e => e.TryGetProperty("publishedVersion", out var p) && p.ValueKind == JsonValueKind.Number);
        var code = entry.GetProperty("code").GetString()!;
        Assert.True(entry.GetProperty("active").GetBoolean());
        var versions = await supervisor.GetFromJsonAsync<JsonElement>($"/api/countries/JM/workflow/library/product/{code}/versions", ct);
        var publishedId = versions.EnumerateArray().First(v => v.GetProperty("status").GetString() == "Published").GetProperty("id").GetGuid();

        // Classifications, then a clone under a new code and a new version of the same code.
        (await supervisor.PutAsJsonAsync($"/api/countries/JM/workflow/library/product/{code}/classifications", new { classifications = Classes }, ct)).EnsureSuccessStatusCode();
        Assert.Contains("visitor", (await supervisor.GetFromJsonAsync<string[]>("/api/countries/JM/workflow/classifications", ct))!);
        var clone = await supervisor.PostAsJsonAsync($"/api/countries/JM/products/{publishedId}/clone", new { code = "jm-clone", name = "Cloned visit" }, ct);
        Assert.True(clone.IsSuccessStatusCode, await clone.Content.ReadAsStringAsync(ct));
        var cloned = await supervisor.GetFromJsonAsync<JsonElement>("/api/countries/JM/workflow/library/product?classification=visitor", ct);
        Assert.Contains(cloned.EnumerateArray(), e => e.GetProperty("code").GetString() == "jm-clone" && e.GetProperty("latestStatus").GetString() == "Draft");
        (await supervisor.PostAsync($"/api/countries/JM/products/{publishedId}/new-version", null, ct)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await supervisor.PostAsync($"/api/countries/JM/products/{publishedId}/new-version", null, ct)).StatusCode);

        // A package: the preview names the state of each item; a changed package is refused; the import makes drafts.
        var package = await (await supervisor.PostAsJsonAsync("/api/countries/JM/workflow/packages/export", new { productVersions = new[] { publishedId } }, ct)).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>(ct);
        var preview = await (await supervisor.PostAsJsonAsync("/api/countries/JM/workflow/packages/preview", package, ct)).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>(ct);
        var item = preview.GetProperty("items").EnumerateArray().Single(i => i.GetProperty("kind").GetString() == "product");
        Assert.Equal("Identical", item.GetProperty("status").GetString());
        var tampered = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(package.GetRawText())!;
        tampered["source"] = JsonSerializer.SerializeToElement("node:XX");
        Assert.Equal(HttpStatusCode.BadRequest, (await supervisor.PostAsJsonAsync("/api/countries/JM/workflow/packages/preview", tampered, ct)).StatusCode);
        var imported = await supervisor.PostAsJsonAsync("/api/countries/JM/workflow/packages/import", new { package, resolutions = new[] { new { kind = "product", code, action = "rename", newCode = "jm-imported" } } }, ct);
        Assert.True(imported.IsSuccessStatusCode, await imported.Content.ReadAsStringAsync(ct));
        var result = (await imported.Content.ReadFromJsonAsync<JsonElement>(ct)).EnumerateArray().Single(r => r.GetProperty("kind").GetString() == "product");
        Assert.Equal("jm-imported", result.GetProperty("code").GetString());
        Assert.Equal(1, result.GetProperty("versionNumber").GetInt32());

        // Stop offering: a reason is required, the home hides the product, and only then may it be archived.
        Assert.Equal(HttpStatusCode.Conflict, (await supervisor.PostAsync($"/api/countries/JM/workflow/library/product/{code}/archive", null, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await supervisor.PostAsJsonAsync($"/api/countries/JM/products/by-code/{code}/deactivate", new { reason = "" }, ct)).StatusCode);
        (await supervisor.PostAsJsonAsync($"/api/countries/JM/products/by-code/{code}/deactivate", new { reason = "Paused for a policy review" }, ct)).EnsureSuccessStatusCode();
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.EnumerateArray().All(p => p.GetProperty("productCode").GetString() != code), "product withdrawn at the home");
        (await supervisor.PostAsync($"/api/countries/JM/workflow/library/product/{code}/archive", null, ct)).EnsureSuccessStatusCode();
        Assert.DoesNotContain((await supervisor.GetFromJsonAsync<JsonElement>("/api/countries/JM/workflow/library/product", ct)).EnumerateArray(), e => e.GetProperty("code").GetString() == code);
        Assert.Equal(HttpStatusCode.Conflict, (await supervisor.PostAsync($"/api/countries/JM/products/by-code/{code}/activate", null, ct)).StatusCode);
        (await supervisor.PostAsync($"/api/countries/JM/workflow/library/product/{code}/restore", null, ct)).EnsureSuccessStatusCode();
        (await supervisor.PostAsync($"/api/countries/JM/products/by-code/{code}/activate", null, ct)).EnsureSuccessStatusCode();
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.EnumerateArray().Any(p => p.GetProperty("productCode").GetString() == code), "product offered again");
    }

    [Fact]
    public async Task A_supervisor_returns_a_run_to_an_earlier_step_and_terminates_it_into_manual_review()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var home = stack.Client("home");
        var sim = stack.Client("simulators");
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");
        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, sim, $"wfc-{Guid.NewGuid():N}@example.test", ct));
        await TravellerFlow.ActivateProfileAsync(home, "Noor", $"Ctl{Guid.NewGuid():N}"[..12], $"CT{Random.Shared.Next(1000000, 9999999)}", ct);
        await TravellerFlow.ApplyAndPayAsync(home, sim, ["JM"], ct);

        var officer = await TravellerFlow.SignedInAsync(stack, "JM", "officer@jm.vnti.test");
        var supervisor = await TravellerFlow.SignedInAsync(stack, "JM", "supervisor@jm.vnti.test");
        var queue = await PilotStack.WaitForAsync(() => officer.GetFromJsonAsync<JsonElement>("/api/countries/JM/applications?status=UnderReview", ct), q => q.GetArrayLength() == 1, "JM case under review");
        var caseId = queue[0].GetProperty("id").GetGuid();

        var actions = await supervisor.GetFromJsonAsync<JsonElement>($"/api/countries/JM/applications/{caseId}/workflow/actions", ct);
        Assert.Equal("WaitingHuman", actions.GetProperty("status").GetString());
        Assert.True(actions.GetProperty("canTerminate").GetBoolean());
        var target = actions.GetProperty("returnTargets")[0].GetProperty("stepId").GetString()!;

        // An officer has no workflow.control; the supervisor returns the run, which assesses the case again.
        Assert.Equal(HttpStatusCode.Forbidden, (await officer.PostAsJsonAsync($"/api/countries/JM/applications/{caseId}/workflow/return", new { stepId = target, reason = "Evidence was replaced" }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await supervisor.PostAsJsonAsync($"/api/countries/JM/applications/{caseId}/workflow/return", new { stepId = "no-such-step", reason = "Evidence was replaced" }, ct)).StatusCode);
        // ADR-085: no action on a case nobody claimed, whatever the role.
        var unclaimed = await supervisor.PostAsJsonAsync($"/api/countries/JM/applications/{caseId}/workflow/return", new { stepId = target, reason = "Evidence was replaced" }, ct);
        Assert.Contains("claim-first", await unclaimed.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
        (await supervisor.PostAsync($"/api/countries/JM/applications/{caseId}/claim", null, ct)).EnsureSuccessStatusCode();
        (await supervisor.PostAsJsonAsync($"/api/countries/JM/applications/{caseId}/workflow/return", new { stepId = target, reason = "Evidence was replaced" }, ct)).EnsureSuccessStatusCode();
        await PilotStack.WaitForAsync(
            () => supervisor.GetFromJsonAsync<JsonElement>($"/api/countries/JM/applications/{caseId}/workflow/run", ct),
            r => r.GetProperty("run").GetProperty("status").GetString() == "WaitingHuman" && r.GetProperty("history").EnumerateArray().Any(h => h.GetProperty("outcome").GetString() == "returned"),
            "run back at the human task");

        // Terminated: no automatic outcome; a supervisor decides by hand.
        Assert.Equal(HttpStatusCode.Conflict, (await supervisor.PostAsJsonAsync($"/api/countries/JM/applications/{caseId}/workflow/terminate", new { reason = "Policy changed during review" }, ct)).StatusCode);
        (await supervisor.PostAsync($"/api/countries/JM/applications/{caseId}/claim", null, ct)).EnsureSuccessStatusCode();
        (await supervisor.PostAsJsonAsync($"/api/countries/JM/applications/{caseId}/workflow/terminate", new { reason = "Policy changed during review" }, ct)).EnsureSuccessStatusCode();
        actions = await supervisor.GetFromJsonAsync<JsonElement>($"/api/countries/JM/applications/{caseId}/workflow/actions", ct);
        Assert.Equal("Terminated", actions.GetProperty("status").GetString());
        Assert.False(actions.GetProperty("canTerminate").GetBoolean());
        var detail = await supervisor.GetFromJsonAsync<JsonElement>($"/api/countries/JM/applications/{caseId}", ct);
        Assert.Equal("UnderReview", detail.GetProperty("summary").GetProperty("status").GetString());
        Assert.False(detail.TryGetProperty("allowedOutcomes", out var outcomes) && outcomes.ValueKind == JsonValueKind.Array);
        (await supervisor.PostAsync($"/api/countries/JM/applications/{caseId}/claim", null, ct)).EnsureSuccessStatusCode();
        var decided = await supervisor.PostAsJsonAsync($"/api/countries/JM/applications/{caseId}/decision", new { outcome = "Grant", reasonCode = "criteria-met", reasonText = (string?)null }, ct);
        Assert.True(decided.IsSuccessStatusCode, await decided.Content.ReadAsStringAsync(ct));
        await TravellerFlow.WaitForStatusAsync(home, "JM", "Granted", ct);
        Assert.Equal("Terminated", (await supervisor.GetFromJsonAsync<JsonElement>($"/api/countries/JM/applications/{caseId}/workflow/run", ct)).GetProperty("run").GetProperty("status").GetString());
    }
}
