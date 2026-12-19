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

        // OP item 30: the export is in AMAN's shape and carries the activity the workflow uses.
        var package = await (await supervisor.PostAsJsonAsync("/api/countries/TT/workflow/packages/export", new { productVersions = new[] { v2.GetProperty("id").GetGuid() } }, ct)).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.Equal(2, package.GetProperty("formatVersion").GetInt32());
        Assert.Equal(1, package.GetProperty("workflows").GetArrayLength());
        Assert.Equal(JsonValueKind.Array, package.GetProperty("activityBlocks").ValueKind);
        Assert.Equal(v2.GetProperty("productCode").GetString(), package.GetProperty("roots")[0].GetProperty("code").GetString());
        Assert.Equal("EXTRA_DOCS", Assert.Single(package.GetProperty("activities").EnumerateArray()).GetProperty("code").GetString());
        var preview = await (await supervisor.PostAsJsonAsync("/api/countries/TT/workflow/packages/preview", package, ct)).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.Contains(preview.GetProperty("items").EnumerateArray(), i => i.GetProperty("kind").GetString() == "activity" && i.GetProperty("status").GetString() == "Identical");

        // The traveller is asked; the answer lets the run continue.
        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, sim, $"docs-{Guid.NewGuid():N}@example.test", ct));
        await TravellerFlow.ActivateProfileAsync(home, "Lina", $"Docs{Guid.NewGuid():N}"[..12], $"DC{Random.Shared.Next(1000000, 9999999)}", ct);
        await TravellerFlow.ApplyAndPayAsync(home, sim, ["TT"], ct);
        var asked = (await TravellerFlow.WaitForStatusAsync(home, "TT", "InformationRequested", ct)).Single(d => d.GetProperty("destination").GetString() == "TT");
        var request = asked.GetProperty("informationRequest");
        Assert.Contains("Bank reference letter", request.GetProperty("question").GetString(), StringComparison.Ordinal);
        // O37: the request names the document; an answer without it is refused, the file goes with the answer.
        Assert.Equal("Bank reference letter", Assert.Single(request.GetProperty("documents").EnumerateArray()).GetProperty("name").GetString());
        var draftId = asked.GetProperty("id").GetGuid();
        var textOnly = await home.PostAsJsonAsync($"/api/traveller/applications/{draftId}/response", new { informationRequestId = request.GetProperty("id").GetGuid(), response = "Added to my profile." }, ct);
        Assert.Equal(HttpStatusCode.BadRequest, textOnly.StatusCode);
        var notPdf = await home.PostAsJsonAsync($"/api/traveller/applications/{draftId}/response", new
        {
            informationRequestId = request.GetProperty("id").GetGuid(),
            files = new[] { new { code = "rfi-1", fileName = "letter.pdf", mediaType = "application/pdf", contentBase64 = Convert.ToBase64String("not a pdf"u8.ToArray()) } },
        }, ct);
        Assert.Equal(HttpStatusCode.BadRequest, notPdf.StatusCode);
        var pdf = Convert.ToBase64String("%PDF-1.4\n% synthetic bank reference letter\n%%EOF\n"u8.ToArray());
        var answered = await home.PostAsJsonAsync($"/api/traveller/applications/{draftId}/response", new
        {
            informationRequestId = request.GetProperty("id").GetGuid(),
            response = "Here is the letter.",
            files = new[] { new { code = "rfi-1", fileName = "letter.pdf", mediaType = "application/pdf", contentBase64 = pdf } },
        }, ct);
        Assert.True(answered.IsSuccessStatusCode, await answered.Content.ReadAsStringAsync(ct));
        await PilotStack.WaitForAsync(async () => (await home.GetFromJsonAsync<JsonElement>("/api/traveller/applications", ct)).EnumerateArray().ToList(),
            d => d.Any(x => x.GetProperty("destination").GetString() == "TT" && x.GetProperty("status").GetString() != "InformationRequested"), "TT run continued");
        var runs = await PilotStack.WaitForAsync(() => supervisor.GetFromJsonAsync<JsonElement>("/api/countries/TT/workflow/runs", ct), r => r.GetProperty("total").GetInt32() == 1, "TT run");
        var run = await supervisor.GetFromJsonAsync<JsonElement>($"/api/countries/TT/workflow/runs/{runs.GetProperty("items")[0].GetProperty("id").GetGuid()}", ct);
        Assert.Contains(run.GetProperty("history").EnumerateArray(), h => h.GetProperty("stepId").GetString() == "docs" && h.GetProperty("outcome").GetString() == "received");

        // The officer sees what was asked and the file, labelled with the requested document's name.
        var caseId = runs.GetProperty("items")[0].GetProperty("applicationId").GetGuid();
        var detail = await supervisor.GetFromJsonAsync<JsonElement>($"/api/countries/TT/applications/{caseId}", ct);
        var rfi = Assert.Single(detail.GetProperty("informationRequests").EnumerateArray());
        Assert.Equal("Here is the letter.", rfi.GetProperty("response").GetString());
        Assert.Contains(detail.GetProperty("attachments").EnumerateArray(), a => a.GetProperty("label").GetString() == "Bank reference letter" && a.GetProperty("fileName").GetString() == "letter.pdf");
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
