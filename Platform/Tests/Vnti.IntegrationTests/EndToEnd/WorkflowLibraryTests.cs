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
    public async Task An_officer_runs_the_checks_again_and_the_case_comes_back_to_them()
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
        var queue = await PilotStack.WaitForAsync(() => officer.GetFromJsonAsync<JsonElement>("/api/countries/JM/applications?status=UnderReview", ct), q => q.GetArrayLength() == 1, "JM case under review");
        var caseId = queue[0].GetProperty("id").GetGuid();

        var actions = await officer.GetFromJsonAsync<JsonElement>($"/api/countries/JM/applications/{caseId}/workflow/actions", ct);
        Assert.Equal("WaitingHuman", actions.GetProperty("status").GetString());
        Assert.True(actions.GetProperty("canRunAgain").GetBoolean());
        var before = (await officer.GetFromJsonAsync<JsonElement>($"/api/countries/JM/applications/{caseId}", ct)).GetProperty("checks").GetArrayLength();

        // ADR-092: a reason and a claim, nothing else; the run goes through its checks again and comes back to the officer.
        Task<HttpResponseMessage> AgainAsync(string reason) => officer.PostAsJsonAsync($"/api/countries/JM/applications/{caseId}/workflow/run-again", new { reason }, ct);
        Assert.Contains("claim-first", await (await AgainAsync("The register was down")).Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
        // ADR-097: opening claims for a supervisor too, and leaving the page without doing anything frees the case at once.
        var supervisor = await TravellerFlow.SignedInAsync(stack, "JM", "supervisor@jm.vnti.test");
        async Task<JsonElement> OpenAsync(HttpClient who)
        {
            var response = await who.PostAsync($"/api/countries/JM/applications/{caseId}/open", null, ct);
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(ct));
            return await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        }

        async Task LeaveAsync(HttpClient who, JsonElement claim) => (await who.PostAsJsonAsync($"/api/countries/JM/applications/{caseId}/leave", new { activeAt = claim.GetProperty("activeAt").GetDateTimeOffset() }, ct)).EnsureSuccessStatusCode();
        var first = await OpenAsync(supervisor);
        Assert.Equal("mine", first.GetProperty("state").GetString());
        Assert.Equal("other", (await OpenAsync(officer)).GetProperty("state").GetString());
        var second = await OpenAsync(supervisor); // the same case in a second tab: closing the first one keeps it
        await LeaveAsync(supervisor, first);
        Assert.Equal("other", (await OpenAsync(officer)).GetProperty("state").GetString());
        await LeaveAsync(supervisor, second);
        var mine = await OpenAsync(officer);
        Assert.Equal("mine", mine.GetProperty("state").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await AgainAsync(" ")).StatusCode);
        (await AgainAsync("The register was down")).EnsureSuccessStatusCode();
        var detail = await PilotStack.WaitForAsync(
            () => officer.GetFromJsonAsync<JsonElement>($"/api/countries/JM/applications/{caseId}", ct),
            d => d.GetProperty("checks").GetArrayLength() > before && d.GetProperty("summary").GetProperty("status").GetString() == "UnderReview" && d.GetProperty("summary").GetProperty("openTaskId").ValueKind == JsonValueKind.String,
            "run back at the officer with new results");
        await LeaveAsync(officer, detail.GetProperty("claim")); // worked on: leaving the page does not let go of it
        detail = await officer.GetFromJsonAsync<JsonElement>($"/api/countries/JM/applications/{caseId}", ct);
        Assert.Equal("mine", detail.GetProperty("claim").GetProperty("state").GetString()); // the officer keeps the case

        var decided = await officer.PostAsJsonAsync($"/api/countries/JM/applications/{caseId}/decision", new { outcome = "Grant", reasonCode = "criteria-met", reasonText = (string?)null }, ct);
        Assert.True(decided.IsSuccessStatusCode, await decided.Content.ReadAsStringAsync(ct));
        await TravellerFlow.WaitForStatusAsync(home, "JM", "Granted", ct);
        Assert.Equal(HttpStatusCode.Conflict, (await AgainAsync("After the decision")).StatusCode);
    }
}
