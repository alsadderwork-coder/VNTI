using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// Officer portal plan item 28 (BRD-002): the country's activity catalogue. A Document activity is drafted, published by
/// a second supervisor, copied into a service version when it is submitted, and at run time asks the traveller; the
/// run waits for the answer and continues. Synthetic data only.
/// </summary>
public sealed class ActivityCatalogueTests(PostgresFixture postgres)
{
    [Fact]
    public async Task A_published_document_activity_asks_the_traveller_and_the_run_continues_on_the_answer()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var home = stack.Client("home-tt");
        var sim = stack.Client("simulators");
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");
        var supervisor = await TravellerFlow.SignedInAsync(stack, "TT", "supervisor@tt.vnti.test");
        var second = await TravellerFlow.SignedInAsync(stack, "TT", "supervisor2@tt.vnti.test");

        // Built-in activities are listed as operational entries; a country cannot add an operational one.
        var list = await supervisor.GetFromJsonAsync<JsonElement>("/api/countries/TT/workflow/activities", ct);
        Assert.Contains(list.GetProperty("builtIn").EnumerateArray(), a => a.GetProperty("code").GetString() == "screening" && a.GetProperty("category").GetString() == "operational");
        var operational = await supervisor.PostAsJsonAsync("/api/countries/TT/workflow/activities", Activity("MY_SCREENING", "operational"), ct);
        Assert.Equal(HttpStatusCode.BadRequest, operational.StatusCode);

        var created = await supervisor.PostAsJsonAsync("/api/countries/TT/workflow/activities", Activity("EXTRA_DOCS", "document"), ct);
        Assert.True(created.IsSuccessStatusCode, await created.Content.ReadAsStringAsync(ct));
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("id").GetGuid();
        (await supervisor.PostAsJsonAsync($"/api/countries/TT/workflow/activities/{id}/submit", new { note = "First version" }, ct)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await supervisor.PostAsync($"/api/countries/TT/workflow/activities/{id}/approve", null, ct)).StatusCode);
        (await second.PostAsync($"/api/countries/TT/workflow/activities/{id}/approve", null, ct)).EnsureSuccessStatusCode();
        var catalogue = await supervisor.GetFromJsonAsync<JsonElement>("/api/countries/TT/workflow/catalogue", ct);
        Assert.Contains(catalogue.GetProperty("countryActivities").EnumerateArray(), a => a.GetProperty("code").GetString() == "EXTRA_DOCS" && a.GetProperty("waits").GetBoolean());

        // A service version that starts with the catalogue activity; the submitted version carries its copy.
        await TravellerFlow.PublishVersionAsync(stack, "TT", definition =>
        {
            var steps = definition["workflow"]!["steps"]!.AsArray();
            var first = steps[0]!["id"]!.GetValue<string>();
            steps.Insert(0, JsonNode.Parse($$"""{ "id": "docs", "type": "activity", "activity": "EXTRA_DOCS", "next": "{{first}}" }"""));
        }, ct, home);
        var products = await supervisor.GetFromJsonAsync<JsonElement>("/api/countries/TT/products", ct);
        var v2 = products.EnumerateArray().Single(p => p.GetProperty("versionNumber").GetInt32() == 2);
        Assert.Contains("\"requestInformation\"", v2.GetProperty("definitionJson").GetString()!, StringComparison.Ordinal);

        // The traveller is asked; the answer lets the run continue.
        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, sim, $"docs-{Guid.NewGuid():N}@example.test", ct));
        await TravellerFlow.ActivateProfileAsync(home, "Lina", $"Docs{Guid.NewGuid():N}"[..12], $"DC{Random.Shared.Next(1000000, 9999999)}", ct);
        await TravellerFlow.ApplyAndPayAsync(home, sim, ["TT"], ct);
        var asked = (await TravellerFlow.WaitForStatusAsync(home, "TT", "InformationRequested", ct)).Single(d => d.GetProperty("destination").GetString() == "TT");
        var request = asked.GetProperty("informationRequest");
        Assert.Contains("Bank reference letter", request.GetProperty("question").GetString(), StringComparison.Ordinal);
        (await home.PostAsJsonAsync($"/api/traveller/applications/{asked.GetProperty("id").GetGuid()}/response", new { informationRequestId = request.GetProperty("id").GetGuid(), response = "Added to my profile." }, ct)).EnsureSuccessStatusCode();
        await PilotStack.WaitForAsync(async () => (await home.GetFromJsonAsync<JsonElement>("/api/traveller/applications", ct)).EnumerateArray().ToList(),
            d => d.Any(x => x.GetProperty("destination").GetString() == "TT" && x.GetProperty("status").GetString() != "InformationRequested"), "TT run continued");
        var runs = await PilotStack.WaitForAsync(() => supervisor.GetFromJsonAsync<JsonElement>("/api/countries/TT/workflow/runs", ct), r => r.GetProperty("total").GetInt32() == 1, "TT run");
        var run = await supervisor.GetFromJsonAsync<JsonElement>($"/api/countries/TT/workflow/runs/{runs.GetProperty("items")[0].GetProperty("id").GetGuid()}", ct);
        Assert.Contains(run.GetProperty("history").EnumerateArray(), h => h.GetProperty("stepId").GetString() == "docs" && h.GetProperty("outcome").GetString() == "received");
    }

    private static object Activity(string code, string category) => new
    {
        code,
        body = new
        {
            category,
            name = new { en = "Extra documents", ar = "وثائق إضافية" },
            description = new { en = "Asks for a bank reference letter.", ar = "يطلب خطاب مرجعي من البنك." },
            icon = "file",
            colour = "#84cc16",
            appliesTo = new[] { "application" },
            autoProcess = false,
            request = new { question = "Please add these documents to your profile:", respondWithinDays = 7, documents = new[] { new { name = "Bank reference letter", required = true } } },
        },
    };
}
