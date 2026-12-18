using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// ADR-059: a country designs forms in its forms library, chooses one per applicant nationality in its service, and
/// may take no payment when a traveller adds it. Synthetic data only.
/// </summary>
public sealed class ApplicantFormTests(PostgresFixture postgres)
{
    private static JsonNode Layout(string employerLabel) => JsonNode.Parse($$"""
        {
          "rows": [
            { "id": "r1", "columnCount": 1, "columns": [ { "id": "c1", "controls": [ { "id": "heading-1", "kind": "heading", "label": { "en": "Employment", "ar": "العمل" } } ] } ] },
            { "id": "r2", "columnCount": 2, "columns": [
              { "id": "c2", "controls": [ { "id": "employer", "kind": "textbox", "label": { "en": "{{employerLabel}}", "ar": "جهة العمل" }, "required": true } ] },
              { "id": "c3", "controls": [ { "id": "employed-since", "kind": "datepicker", "label": { "en": "Employed since", "ar": "تاريخ بدء العمل" } } ] } ] },
            { "id": "r3", "columnCount": 1, "columns": [ { "id": "c4", "controls": [ { "id": "confirm", "kind": "toggle", "label": { "en": "I confirm the details", "ar": "أؤكد صحة البيانات" }, "required": true } ] } ] }
          ]
        }
        """)!;

    [Fact]
    public async Task A_nationality_fills_in_its_form_and_a_country_without_payment_receives_the_request_at_once()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var home = stack.Client("home");
        var sim = stack.Client("simulators");
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");
        var supervisor = await TravellerFlow.SignedInAsync(stack, "JM", "supervisor@jm.vnti.test");
        var second = await TravellerFlow.SignedInAsync(stack, "JM", "supervisor2@jm.vnti.test");

        // The forms library: a bad layout is refused, a good one saved; the officer may not design forms.
        var bad = await supervisor.PutAsJsonAsync("/api/countries/JM/forms/SYR-DETAILS", new { name = new { en = "x" }, layout = new { rows = Array.Empty<object>() } }, ct);
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        var saved = await supervisor.PutAsJsonAsync("/api/countries/JM/forms/syr-details", new { name = new { en = "Syrian applicants", ar = "المتقدمون السوريون" }, layout = Layout("Employer") }, ct);
        Assert.True(saved.IsSuccessStatusCode, await saved.Content.ReadAsStringAsync(ct));
        Assert.Equal("SYR-DETAILS", (await saved.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("code").GetString());
        var officer = await TravellerFlow.SignedInAsync(stack, "JM", "officer@jm.vnti.test");
        Assert.Equal(HttpStatusCode.Forbidden, (await officer.GetAsync("/api/countries/JM/forms", ct)).StatusCode);

        // A service version names the form for SYR and takes no payment; submission copies the layout in.
        var current = (await supervisor.GetFromJsonAsync<JsonElement>("/api/countries/JM/products", ct)).EnumerateArray().First(p => p.GetProperty("status").GetString() == "Published");
        var definition = JsonNode.Parse(current.GetProperty("definitionJson").GetString()!)!.AsObject();
        definition["forms"] = JsonNode.Parse("""[{ "code": "SYR-DETAILS", "nationalities": ["SYR"] }]""");
        definition["paymentRequired"] = false;
        var created = await supervisor.PostAsJsonAsync("/api/countries/JM/products", new { productCode = current.GetProperty("productCode").GetString(), name = "JM pre-clearance (forms)", definition }, ct);
        Assert.True(created.IsSuccessStatusCode, await created.Content.ReadAsStringAsync(ct));
        var draftId = (await created.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("id").GetGuid();
        var listed = await supervisor.GetFromJsonAsync<JsonElement>("/api/countries/JM/forms", ct);
        Assert.Contains(listed[0].GetProperty("usedBy").EnumerateArray(), u => u.GetString()!.StartsWith("JM-PRECLEARANCE", StringComparison.Ordinal));
        Assert.Equal(HttpStatusCode.Conflict, (await supervisor.PostAsync("/api/countries/JM/forms/SYR-DETAILS/delete", null, ct)).StatusCode);

        var submitted = await supervisor.PostAsJsonAsync($"/api/countries/JM/products/{draftId}/publish", new { changeNote = "Form for Syrian applicants, no payment" }, ct);
        Assert.True(submitted.IsSuccessStatusCode, await submitted.Content.ReadAsStringAsync(ct));
        // A later change to the library form does not change the submitted version.
        (await supervisor.PutAsJsonAsync("/api/countries/JM/forms/SYR-DETAILS", new { name = new { en = "Syrian applicants" }, layout = Layout("Employer (changed later)") }, ct)).EnsureSuccessStatusCode();
        (await second.PostAsync($"/api/countries/JM/products/{draftId}/approve", null, ct)).EnsureSuccessStatusCode();
        var catalogue = await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.EnumerateArray().Any(p => p.GetProperty("name").GetString() == "JM pre-clearance (forms)"), "new version in catalogue");
        var publication = catalogue.EnumerateArray().First(p => p.GetProperty("destination").GetString() == "JM").GetProperty("publication");
        Assert.False(publication.GetProperty("paymentRequired").GetBoolean());
        Assert.Contains("\"Employer\"", publication.GetProperty("forms").GetRawText(), StringComparison.Ordinal);
        Assert.DoesNotContain("changed later", publication.GetProperty("forms").GetRawText(), StringComparison.Ordinal);

        // A Syrian applicant must fill in the form: missing or unconfirmed answers are refused at home.
        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, sim, $"form-syr-{Guid.NewGuid():N}@example.test", ct));
        await TravellerFlow.ActivateProfileAsync(home, "Lina", $"Form{Guid.NewGuid():N}"[..12], $"SY{Random.Shared.Next(1000000, 9999999)}", ct, nationality: "SYR");
        Task<HttpResponseMessage> Submit(Dictionary<string, string> answers) => home.PostAsJsonAsync("/api/traveller/submissions", new
        {
            consentGiven = true,
            items = new[] { new { destination = "JM", productCode = "JM-PRECLEARANCE", expedited = false, answers } },
        }, ct);
        var missing = await Submit(new Dictionary<string, string>(TravellerFlow.Answers));
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Contains("Employer", await missing.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
        var unconfirmed = await Submit(new Dictionary<string, string>(TravellerFlow.Answers) { ["employer"] = "Synthetic Trading Co", ["confirm"] = "no" });
        Assert.Equal(HttpStatusCode.BadRequest, unconfirmed.StatusCode);
        var badDate = await Submit(new Dictionary<string, string>(TravellerFlow.Answers) { ["employer"] = "Synthetic Trading Co", ["confirm"] = "yes", ["employed-since"] = "2020-13-40" });
        Assert.Equal(HttpStatusCode.BadRequest, badDate.StatusCode);
        var ok = await Submit(new Dictionary<string, string>(TravellerFlow.Answers) { ["employer"] = "Synthetic Trading Co", ["confirm"] = "yes", ["employed-since"] = "2020-02-01" });
        Assert.True(ok.IsSuccessStatusCode, await ok.Content.ReadAsStringAsync(ct));

        // No payment: the destination receives and assesses the request without a checkout.
        var drafts = await PilotStack.WaitForAsync(
            async () => (await home.GetFromJsonAsync<JsonElement>("/api/traveller/applications", ct)).EnumerateArray().ToList(),
            d => d.Any(x => x.GetProperty("destination").GetString() == "JM" && x.GetProperty("status").GetString() is "InAssessment" or "Granted" or "PaymentRequired"),
            "JM received the request");
        Assert.DoesNotContain(drafts, x => x.GetProperty("status").GetString() == "PaymentRequired");

        // The officer reads the answers under the labels they were asked with, marked with the form.
        var queue = await PilotStack.WaitForAsync(() => officer.GetFromJsonAsync<JsonElement>("/api/countries/JM/applications", ct), q => q.GetArrayLength() == 1, "JM case");
        var detail = await officer.GetFromJsonAsync<JsonElement>($"/api/countries/JM/applications/{queue[0].GetProperty("id").GetGuid()}", ct);
        var employer = detail.GetProperty("answers").EnumerateArray().Single(a => a.GetProperty("id").GetString() == "employer");
        Assert.Equal("Employer", employer.GetProperty("label").GetString());
        Assert.Equal("SYR-DETAILS", employer.GetProperty("form").GetString());
        Assert.Equal("Synthetic Trading Co", employer.GetProperty("value").GetString());
        Assert.Equal(JsonValueKind.Null, detail.GetProperty("payment").ValueKind);

        // Another nationality gets no form: the service's own questions are enough.
        var other = stack.Client("home");
        PilotStack.UseToken(other, await TravellerFlow.RegisterAndSignInAsync(other, sim, $"form-jor-{Guid.NewGuid():N}@example.test", ct));
        await TravellerFlow.ActivateProfileAsync(other, "Sami", $"Form{Guid.NewGuid():N}"[..12], $"JO{Random.Shared.Next(1000000, 9999999)}", ct);
        var plain = await other.PostAsJsonAsync("/api/traveller/submissions", new
        {
            consentGiven = true,
            items = new[] { new { destination = "JM", productCode = "JM-PRECLEARANCE", expedited = false, answers = TravellerFlow.Answers } },
        }, ct);
        Assert.True(plain.IsSuccessStatusCode, await plain.Content.ReadAsStringAsync(ct));
    }
}
