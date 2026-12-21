using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// Officer portal plan item 28 (BRD-002), changed by ADR-071: the country's activity catalogue. A Document activity is
/// refused (the officer asks for documents from the case); an Additional information activity names a form of the
/// library, is published by a second supervisor, copied into a service version when it is submitted, and at run time
/// asks the traveller to fill the form in; the run waits for the answer and continues. The officer then asks for a
/// document from the claimed case, and a Notification step tells the officers. Synthetic data only.
/// </summary>
public sealed class ActivityCatalogueTests(PostgresFixture postgres)
{
    private static readonly JsonNode TravelForm = JsonNode.Parse("""
        { "rows": [ { "id": "r1", "columnCount": 1, "columns": [ { "id": "c1", "controls": [ { "id": "countries", "kind": "textbox", "label": { "en": "Countries visited in the last five years", "ar": "الدول التي زرتها خلال السنوات الخمس الأخيرة" }, "required": true } ] } ] } ] }
        """)!;

    [Fact]
    public async Task An_information_activity_asks_its_form_and_the_officer_asks_for_documents_and_is_notified()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var home = stack.Client("home-tt");
        var sim = stack.Client("simulators");
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");
        var supervisor = await TravellerFlow.SignedInAsync(stack, "TT", "supervisor@tt.vnti.test");
        var second = await TravellerFlow.SignedInAsync(stack, "TT", "supervisor2@tt.vnti.test");

        // Built-in activities are listed as operational entries; a country cannot add an operational or a Document one.
        var list = await supervisor.GetFromJsonAsync<JsonElement>("/api/countries/TT/workflow/activities", ct);
        Assert.Contains(list.GetProperty("builtIn").EnumerateArray(), a => a.GetProperty("code").GetString() == "screening" && a.GetProperty("category").GetString() == "operational");
        Assert.Equal(HttpStatusCode.BadRequest, (await supervisor.PostAsJsonAsync("/api/countries/TT/workflow/activities", Activity("MY_SCREENING", "operational", null), ct)).StatusCode);
        var document = await supervisor.PostAsJsonAsync("/api/countries/TT/workflow/activities", Activity("EXTRA_DOCS", "document", null), ct);
        Assert.Equal(HttpStatusCode.BadRequest, document.StatusCode);
        Assert.Contains("officer", await document.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);

        // The form, then the activity that asks it.
        (await supervisor.PutAsJsonAsync("/api/countries/TT/forms/TRAVEL-HISTORY", new { name = new { en = "Travel history", ar = "سجل السفر" }, layout = TravelForm }, ct)).EnsureSuccessStatusCode();
        var created = await supervisor.PostAsJsonAsync("/api/countries/TT/workflow/activities", Activity("TRAVEL_HISTORY", "additionalInformation", "TRAVEL-HISTORY"), ct);
        Assert.True(created.IsSuccessStatusCode, await created.Content.ReadAsStringAsync(ct));
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("id").GetGuid();
        (await supervisor.PostAsJsonAsync($"/api/countries/TT/workflow/activities/{id}/submit", new { note = "First version" }, ct)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await supervisor.PostAsync($"/api/countries/TT/workflow/activities/{id}/approve", null, ct)).StatusCode);
        (await second.PostAsync($"/api/countries/TT/workflow/activities/{id}/approve", null, ct)).EnsureSuccessStatusCode();
        var catalogue = await supervisor.GetFromJsonAsync<JsonElement>("/api/countries/TT/workflow/catalogue", ct);
        Assert.Contains(catalogue.GetProperty("countryActivities").EnumerateArray(), a => a.GetProperty("code").GetString() == "TRAVEL_HISTORY" && a.GetProperty("waits").GetBoolean());

        // A service version that starts with the activity and a notification to officers; the submitted version carries the copy.
        await TravellerFlow.PublishVersionAsync(stack, "TT", definition =>
        {
            var steps = definition["workflow"]!["steps"]!.AsArray();
            var first = steps[0]!["id"]!.GetValue<string>();
            // Officer review instead of the automated grant, so the officer can claim the case afterwards.
            for (var i = 0; i < steps.Count; i++)
            {
                if (steps[i]!["type"]!.GetValue<string>() == "autoGrant")
                {
                    steps[i] = JsonNode.Parse($$"""{ "id": "{{steps[i]!["id"]!.GetValue<string>()}}", "type": "humanTask", "role": "officer", "next": "{{steps[i]!["next"]!.GetValue<string>()}}" }""");
                }
            }

            steps.Insert(0, JsonNode.Parse($$"""{ "id": "tell", "type": "notification", "next": "{{first}}", "notification": { "message": "Case {applicationNumber} has answered its travel history.", "recipients": "officers", "officerRole": "officer" } }"""));
            steps.Insert(0, JsonNode.Parse("""{ "id": "docs", "type": "activity", "activity": "TRAVEL_HISTORY", "next": "tell" }"""));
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
        Assert.Equal("TRAVEL_HISTORY", Assert.Single(package.GetProperty("activities").EnumerateArray()).GetProperty("code").GetString());
        var preview = await (await supervisor.PostAsJsonAsync("/api/countries/TT/workflow/packages/preview", package, ct)).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.Contains(preview.GetProperty("items").EnumerateArray(), i => i.GetProperty("kind").GetString() == "activity" && i.GetProperty("status").GetString() == "Identical");

        // The traveller is asked to fill the form in; the answer lets the run continue.
        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, sim, $"docs-{Guid.NewGuid():N}@example.test", ct));
        await TravellerFlow.ActivateProfileAsync(home, "Lina", $"Docs{Guid.NewGuid():N}"[..12], $"DC{Random.Shared.Next(1000000, 9999999)}", ct);
        await TravellerFlow.ApplyAndPayAsync(home, sim, ["TT"], ct);
        var asked = (await TravellerFlow.WaitForStatusAsync(home, "TT", "InformationRequested", ct)).Single(d => d.GetProperty("destination").GetString() == "TT");
        var request = asked.GetProperty("informationRequest");
        Assert.Equal("TRAVEL-HISTORY", request.GetProperty("form").GetProperty("code").GetString());
        var draftId = asked.GetProperty("id").GetGuid();
        var empty = await home.PostAsJsonAsync($"/api/traveller/applications/{draftId}/response", new { informationRequestId = request.GetProperty("id").GetGuid(), response = "See form." }, ct);
        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);
        var answered = await home.PostAsJsonAsync($"/api/traveller/applications/{draftId}/response", new
        {
            informationRequestId = request.GetProperty("id").GetGuid(),
            response = "Form filled in.",
            answers = new Dictionary<string, string> { ["countries"] = "JAM, BRB" },
        }, ct);
        Assert.True(answered.IsSuccessStatusCode, await answered.Content.ReadAsStringAsync(ct));
        var runs = await PilotStack.WaitForAsync(() => supervisor.GetFromJsonAsync<JsonElement>("/api/countries/TT/workflow/runs", ct), r => r.GetProperty("total").GetInt32() == 1, "TT run");
        var runId = runs.GetProperty("items")[0].GetProperty("id").GetGuid();
        var run = await PilotStack.WaitForAsync(() => supervisor.GetFromJsonAsync<JsonElement>($"/api/countries/TT/workflow/runs/{runId}", ct),
            r => r.GetProperty("history").EnumerateArray().Any(h => h.GetProperty("stepId").GetString() == "tell"), "notification step ran");
        Assert.Contains(run.GetProperty("history").EnumerateArray(), h => h.GetProperty("stepId").GetString() == "docs" && h.GetProperty("outcome").GetString() == "received");
        Assert.Equal("passed", run.GetProperty("facts").GetProperty("info.docs.result").GetString());
        Assert.Contains(run.GetProperty("history").EnumerateArray(), h => h.GetProperty("stepId").GetString() == "tell" && h.GetProperty("detail").GetString()!.EndsWith("officer(s)", StringComparison.Ordinal));

        // ADR-071: nobody had claimed the case, so every officer account was told; the traveller was not.
        var officer = await TravellerFlow.SignedInAsync(stack, "TT", "officer@tt.vnti.test");
        var notes = await officer.GetFromJsonAsync<JsonElement>("/api/countries/TT/staff-notifications", ct);
        Assert.Equal(1, notes.GetProperty("unread").GetInt32());
        var note = notes.GetProperty("items")[0];
        Assert.StartsWith("Case ", note.GetProperty("message").GetString(), StringComparison.Ordinal);
        Assert.Equal(0, (await supervisor.GetFromJsonAsync<JsonElement>("/api/countries/TT/staff-notifications", ct)).GetProperty("unread").GetInt32());
        (await officer.PostAsync($"/api/countries/TT/staff-notifications/{note.GetProperty("id").GetGuid()}/read", null, ct)).EnsureSuccessStatusCode();
        Assert.Equal(0, (await officer.GetFromJsonAsync<JsonElement>("/api/countries/TT/staff-notifications", ct)).GetProperty("unread").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, (await supervisor.PostAsync($"/api/countries/TT/staff-notifications/{note.GetProperty("id").GetGuid()}/read", null, ct)).StatusCode);

        // The officer claims the case and asks for a document; an unknown form is refused.
        var caseId = runs.GetProperty("items")[0].GetProperty("applicationId").GetGuid();
        await PilotStack.WaitForAsync(() => officer.GetFromJsonAsync<JsonElement>($"/api/countries/TT/applications/{caseId}", ct), c => c.GetProperty("summary").GetProperty("status").GetString() == "UnderReview", "TT case under review");
        (await officer.PostAsync($"/api/countries/TT/applications/{caseId}/claim", null, ct)).EnsureSuccessStatusCode();
        var forms = await officer.GetFromJsonAsync<JsonElement>("/api/countries/TT/information-request-forms", ct);
        Assert.Contains(forms.EnumerateArray(), f => f.GetProperty("code").GetString() == "TRAVEL-HISTORY");
        var unknownForm = await officer.PostAsJsonAsync($"/api/countries/TT/applications/{caseId}/information-requests", new { question = "Please upload the letter.", respondWithinDays = 7, formCode = "NO-SUCH-FORM" }, ct);
        Assert.Equal(HttpStatusCode.BadRequest, unknownForm.StatusCode);
        (await officer.PostAsJsonAsync($"/api/countries/TT/applications/{caseId}/information-requests", new
        {
            question = "Please upload a bank reference letter.",
            respondWithinDays = 7,
            documents = new[] { new { name = "Bank reference letter", required = true } },
        }, ct)).EnsureSuccessStatusCode();
        var docsAsked = (await TravellerFlow.WaitForStatusAsync(home, "TT", "InformationRequested", ct)).Single(d => d.GetProperty("destination").GetString() == "TT");
        var docsRequest = docsAsked.GetProperty("informationRequest");
        Assert.Equal("Bank reference letter", Assert.Single(docsRequest.GetProperty("documents").EnumerateArray()).GetProperty("name").GetString());

        // O37: an answer without the required file is refused; the file goes with the answer.
        var textOnly = await home.PostAsJsonAsync($"/api/traveller/applications/{draftId}/response", new { informationRequestId = docsRequest.GetProperty("id").GetGuid(), response = "Added to my profile." }, ct);
        Assert.Equal(HttpStatusCode.BadRequest, textOnly.StatusCode);
        var pdf = Convert.ToBase64String("%PDF-1.4\n% synthetic bank reference letter\n%%EOF\n"u8.ToArray());
        var withFile = await home.PostAsJsonAsync($"/api/traveller/applications/{draftId}/response", new
        {
            informationRequestId = docsRequest.GetProperty("id").GetGuid(),
            response = "Here is the letter.",
            files = new[] { new { code = "rfi-1", fileName = "letter.pdf", mediaType = "application/pdf", contentBase64 = pdf } },
        }, ct);
        Assert.True(withFile.IsSuccessStatusCode, await withFile.Content.ReadAsStringAsync(ct));
        var detail = await PilotStack.WaitForAsync(() => officer.GetFromJsonAsync<JsonElement>($"/api/countries/TT/applications/{caseId}", ct),
            c => c.GetProperty("informationRequests").EnumerateArray().Any(r => r.GetProperty("response").GetString() == "Here is the letter."), "officer sees the answer");
        Assert.Contains(detail.GetProperty("attachments").EnumerateArray(), a => a.GetProperty("label").GetString() == "Bank reference letter" && a.GetProperty("fileName").GetString() == "letter.pdf");
    }

    private static object Activity(string code, string category, string? formCode) => new
    {
        code,
        body = new
        {
            category,
            name = new { en = "Travel history", ar = "سجل السفر" },
            description = new { en = "Asks for recent travel.", ar = "يطلب السفر الأخير." },
            appliesTo = new[] { "application" },
            autoProcess = false,
            request = new
            {
                question = "Please tell us where you travelled recently.",
                respondWithinDays = 7,
                documents = category == "document" ? new[] { new { name = "Bank reference letter", required = true } } : null,
                formCode,
            },
        },
    };
}
