using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// Financial evidence (FR-FIN): uploads are checked by content type, extraction issues are found by
/// VNTI's own validation, and a destination receives assertions without the document. A product
/// that does not ask for financial evidence receives none (FR-FIN-015).
/// </summary>
public sealed class FinancialEvidenceTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Uploads_are_validated_and_destinations_get_assertions_only()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var home = stack.Client("home-tt"); // ADR-051: a visitor hosted by TT, which decides first
        var sim = stack.Client("simulators");
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");
        // ADR-063: the seeded pre-clearance no longer asks the stay; JM publishes a version that does and judges funds per day of it.
        await TravellerFlow.PublishVersionAsync(stack, "JM", d =>
        {
            d["questions"]!.AsArray().Add(new JsonObject { ["id"] = "stayDays", ["label"] = "Length of stay (days)", ["kind"] = "number", ["required"] = true });
            d["rules"]!.AsArray().Add(new JsonObject
            {
                ["id"] = "funds-evidence", ["dimension"] = "Financial", ["kind"] = "financialEvidence", ["stayAnswer"] = "stayDays", ["minPerDay"] = 100,
                ["values"] = new JsonArray("USD"), ["minConfidence"] = 0.8,
            });
        }, ct, home);
        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, sim, $"fin-{Guid.NewGuid():N}@example.test", ct));
        await TravellerFlow.ActivateProfileAsync(home, "Rana", $"Funds{Guid.NewGuid():N}"[..12], "FIN0000001", ct);

        var pdf = Convert.ToBase64String(Encoding.ASCII.GetBytes("%PDF-1.4 synthetic statement"));
        var notPdf = Convert.ToBase64String(Encoding.ASCII.GetBytes("just text"));
        Assert.Equal(HttpStatusCode.BadRequest, (await home.PostAsJsonAsync("/api/traveller/financial/documents", new { fileName = "statement.pdf", mediaType = "application/pdf", contentBase64 = notPdf }, ct)).StatusCode);

        var flawed = await (await home.PostAsJsonAsync("/api/traveller/financial/documents", new { fileName = "statement-badmath-dup-gap-edited.pdf", mediaType = "application/pdf", contentBase64 = pdf }, ct)).Content.ReadFromJsonAsync<JsonElement>(ct);
        var codes = flawed.GetProperty("issues").EnumerateArray().Select(i => i.GetProperty("code").GetString()).ToList();
        Assert.Contains("arithmetic", codes);
        Assert.Contains("duplicate-transactions", codes);
        Assert.Contains("missing-pages", codes);
        Assert.Contains("authenticity-indicator", codes);
        Assert.False(flawed.GetProperty("assertions").GetProperty("sourceVerified").GetBoolean());

        var clean = await (await home.PostAsJsonAsync("/api/traveller/financial/documents", new { fileName = "statement.pdf", mediaType = "application/pdf", contentBase64 = pdf }, ct)).Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.Empty(clean.GetProperty("issues").EnumerateArray());
        Assert.True(clean.GetProperty("assertions").GetProperty("recurringIncome").GetBoolean());

        await TravellerFlow.ApplyAndPayAsync(home, sim, ["JM", "TT"], ct, new Dictionary<string, string> { ["stayDays"] = "10" });
        var jm = await TravellerFlow.SignedInAsync(stack, "JM", "officer@jm.vnti.test");
        var jmCase = await PilotStack.WaitForAsync(() => jm.GetFromJsonAsync<JsonElement>("/api/countries/JM/applications?status=UnderReview", ct), q => q.GetArrayLength() == 1, "JM review queue");
        var detail = await jm.GetFromJsonAsync<JsonElement>($"/api/countries/JM/applications/{jmCase[0].GetProperty("id").GetGuid()}", ct);
        var financial = detail.GetProperty("package").GetProperty("financial");
        Assert.True(financial.GetProperty("averageBalance").GetDecimal() > 0);
        Assert.Contains("financial.balances", detail.GetProperty("package").GetProperty("disclosedFields").EnumerateArray().Select(f => f.GetString()));
        var finding = detail.GetProperty("findings").EnumerateArray().Single(f => f.GetProperty("ruleId").GetString() == "funds-evidence");
        Assert.Equal("Satisfied", finding.GetProperty("outcome").GetString());
        Assert.Contains("authenticity not established", finding.GetProperty("explanation").GetString(), StringComparison.Ordinal);

        // TT's product does not ask for financial evidence, so nothing financial travels there.
        var drafts = await TravellerFlow.WaitForStatusAsync(home, "TT", "Granted", ct);
        var tt = await TravellerFlow.SignedInAsync(stack, "TT", "supervisor@tt.vnti.test");
        var ttApplications = await tt.GetFromJsonAsync<JsonElement>("/api/countries/TT/applications", ct);
        var ttDetail = await tt.GetFromJsonAsync<JsonElement>($"/api/countries/TT/applications/{ttApplications[0].GetProperty("id").GetGuid()}", ct);
        Assert.Equal(JsonValueKind.Null, ttDetail.GetProperty("package").GetProperty("financial").ValueKind);
        Assert.NotEmpty(drafts);
    }
}
