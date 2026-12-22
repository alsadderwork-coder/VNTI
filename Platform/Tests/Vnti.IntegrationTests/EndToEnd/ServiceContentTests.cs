using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// ADR-040 end to end on JM: a version with service content, a required document and a single entry is published
/// under dual control and reaches the home catalogue; the traveller cannot apply without the document, uploads it,
/// applies, and the JM officer opens the same file; the fees page prices the version like the quote. Synthetic data only.
/// </summary>
public sealed class ServiceContentTests(PostgresFixture postgres)
{
    internal static readonly byte[] Ticket = [.. "%PDF-1.7 synthetic return ticket"u8];

    [Fact]
    public async Task Content_documents_and_entries_reach_the_traveller_and_the_officer_opens_the_document()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        await RunAsync(stack, TestContext.Current.CancellationToken);
    }

    /// <summary>The whole flow; returns the traveller's signed-in home client. Also run with object storage on (ADR-058).</summary>
    internal static async Task<HttpClient> RunAsync(PilotStack stack, CancellationToken ct)
    {
        var home = stack.Client("home");
        var sim = stack.Client("simulators");
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");
        var supervisor = await TravellerFlow.SignedInAsync(stack, "JM", "supervisor@jm.vnti.test");
        var second = await TravellerFlow.SignedInAsync(stack, "JM", "supervisor2@jm.vnti.test");

        // A new version: Arabic content, a required PDF of at most 100 KB, one entry.
        var current = (await supervisor.GetFromJsonAsync<JsonElement>("/api/countries/JM/products", ct)).EnumerateArray().First(p => p.GetProperty("status").GetString() == "Published");
        var definition = JsonNode.Parse(current.GetProperty("definitionJson").GetString()!)!.AsObject();
        TravellerFlow.PayingJm(definition);
        definition["maxEntries"] = 1;
        definition["attachments"] = JsonNode.Parse("""[{ "code": "return-ticket", "label": { "en": "Return ticket", "ar": "تذكرة العودة" }, "required": true, "mediaTypes": ["application/pdf"], "maxSizeKb": 100 }]""");
        definition["content"]!["summary"] = JsonNode.Parse("""{ "en": "Single-entry visit (test).", "ar": "زيارة لمرة واحدة (اختبار)." }""");
        var created = await supervisor.PostAsJsonAsync("/api/countries/JM/products", new { productCode = current.GetProperty("productCode").GetString(), name = "JM single entry with ticket", definition }, ct);
        Assert.True(created.IsSuccessStatusCode, await created.Content.ReadAsStringAsync(ct));
        var draftId = (await created.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("id").GetGuid();

        // The fees page prices it like the quote, with the platform fee from the operator's schedule.
        var fees = await supervisor.GetFromJsonAsync<JsonElement>($"/api/countries/JM/products/{draftId}/fees", ct);
        Assert.Equal(1, fees.GetProperty("maxEntries").GetInt32());
        var standard = fees.GetProperty("standard");
        Assert.Equal(standard.GetProperty("lines").EnumerateArray().Sum(l => l.GetProperty("amount").GetDecimal()), standard.GetProperty("total").GetDecimal());
        Assert.Contains((await supervisor.GetFromJsonAsync<JsonElement>("/api/countries/JM/products/fees", ct)).EnumerateArray(), v => v.GetProperty("versionId").GetGuid() == draftId);

        (await supervisor.PostAsJsonAsync($"/api/countries/JM/products/{draftId}/publish", new { changeNote = "Return ticket required, single entry" }, ct)).EnsureSuccessStatusCode();
        (await second.PostAsync($"/api/countries/JM/products/{draftId}/approve", null, ct)).EnsureSuccessStatusCode();
        var mirrored = await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.EnumerateArray().Any(p => p.GetProperty("name").GetString() == "JM single entry with ticket"), "new version in catalogue");
        var publication = mirrored.EnumerateArray().First(p => p.GetProperty("name").GetString() == "JM single entry with ticket").GetProperty("publication");
        Assert.Equal("زيارة لمرة واحدة (اختبار).", publication.GetProperty("content").GetProperty("summary").GetProperty("ar").GetString());
        Assert.Equal(1, publication.GetProperty("maxEntries").GetInt32());
        Assert.Equal("return-ticket", publication.GetProperty("attachments")[0].GetProperty("code").GetString());

        // Without the document the home refuses the application; a wrong format is refused at upload.
        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, sim, $"svc-{Guid.NewGuid():N}@example.test", ct));
        await TravellerFlow.ActivateProfileAsync(home, "Amal", $"Svc{Guid.NewGuid():N}"[..12], $"SV{Random.Shared.Next(1000000, 9999999)}", ct);
        var productCode = current.GetProperty("productCode").GetString();
        var submission = new { consentGiven = true, items = new[] { new { destination = "JM", productCode, expedited = false, answers = TravellerFlow.Answers } } };
        var refused = await home.PostAsJsonAsync("/api/traveller/submissions", submission, ct);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains("Return ticket", await refused.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
        var png = await home.PostAsJsonAsync("/api/traveller/attachments", new { destination = "JM", productCode, requirementCode = "return-ticket", fileName = "t.png", mediaType = "image/png", contentBase64 = Convert.ToBase64String([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1]) }, ct);
        Assert.Equal(HttpStatusCode.BadRequest, png.StatusCode);

        var upload = await home.PostAsJsonAsync("/api/traveller/attachments", new { destination = "JM", productCode, requirementCode = "return-ticket", fileName = "ticket.pdf", mediaType = "application/pdf", contentBase64 = Convert.ToBase64String(Ticket) }, ct);
        Assert.True(upload.IsSuccessStatusCode, await upload.Content.ReadAsStringAsync(ct));
        Assert.Single((await home.GetFromJsonAsync<JsonElement>("/api/traveller/attachments", ct)).EnumerateArray());
        (await home.PostAsJsonAsync("/api/traveller/submissions", submission, ct)).EnsureSuccessStatusCode();

        // ADR-051 decision 6: the upload was sent with the application and is kept in the profile by its type, for reuse.
        var kept = Assert.Single((await home.GetFromJsonAsync<JsonElement>("/api/traveller/attachments", ct)).EnumerateArray());
        Assert.Equal("*", kept.GetProperty("destination").GetString());
        Assert.Equal("return-ticket", kept.GetProperty("requirementCode").GetString());
        Assert.Single((await home.GetFromJsonAsync<JsonElement>("/api/traveller/attachments?sent=true", ct)).EnumerateArray());

        // The JM officer lists and opens the same file; the stored package keeps no file content.
        var drafts = await TravellerFlow.WaitForStatusAsync(home, "JM", "PaymentRequired", ct);
        (await sim.PostAsync($"/payments/v1/checkouts/{drafts.First(d => d.GetProperty("destination").GetString() == "JM").GetProperty("checkoutUrl").GetString()!.Split('/').Last()}/complete?outcome=paid", null, ct)).EnsureSuccessStatusCode();
        var officer = await TravellerFlow.SignedInAsync(stack, "JM", "officer@jm.vnti.test");
        var queue = await PilotStack.WaitForAsync(() => officer.GetFromJsonAsync<JsonElement>("/api/countries/JM/applications?status=UnderReview", ct), q => q.GetArrayLength() == 1, "JM case under review");
        var caseId = queue[0].GetProperty("id").GetGuid();
        var detail = await officer.GetFromJsonAsync<JsonElement>($"/api/countries/JM/applications/{caseId}", ct);
        var attachment = detail.GetProperty("attachments")[0];
        Assert.Equal("Return ticket", attachment.GetProperty("label").GetString());
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(Ticket)), attachment.GetProperty("sha256").GetString());
        Assert.Equal(JsonValueKind.Null, detail.GetProperty("package").GetProperty("attachments")[0].GetProperty("contentBase64").ValueKind);
        var file = await officer.GetAsync($"/api/countries/JM/applications/{caseId}/attachments/{attachment.GetProperty("id").GetGuid()}", ct);
        file.EnsureSuccessStatusCode();
        Assert.Equal("application/pdf", file.Content.Headers.ContentType?.MediaType);
        Assert.Equal(Ticket, await file.Content.ReadAsByteArrayAsync(ct));
        return home;
    }
}
