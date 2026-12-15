using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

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
        var hub = stack.Client("hub");
        var sim = stack.Client("simulators");
        await PilotStack.WaitForAsync(() => hub.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");
        PilotStack.UseToken(hub, await TravellerFlow.RegisterAndSignInAsync(hub, sim, $"fin-{Guid.NewGuid():N}@example.test", ct));
        await TravellerFlow.ActivateProfileAsync(hub, "Rana", $"Funds{Guid.NewGuid():N}"[..12], "FIN0000001", ct);

        var pdf = Convert.ToBase64String(Encoding.ASCII.GetBytes("%PDF-1.4 synthetic statement"));
        var notPdf = Convert.ToBase64String(Encoding.ASCII.GetBytes("just text"));
        Assert.Equal(HttpStatusCode.BadRequest, (await hub.PostAsJsonAsync("/api/traveller/financial/documents", new { fileName = "statement.pdf", mediaType = "application/pdf", contentBase64 = notPdf }, ct)).StatusCode);

        var flawed = await (await hub.PostAsJsonAsync("/api/traveller/financial/documents", new { fileName = "statement-badmath-dup-gap-edited.pdf", mediaType = "application/pdf", contentBase64 = pdf }, ct)).Content.ReadFromJsonAsync<JsonElement>(ct);
        var codes = flawed.GetProperty("issues").EnumerateArray().Select(i => i.GetProperty("code").GetString()).ToList();
        Assert.Contains("arithmetic", codes);
        Assert.Contains("duplicate-transactions", codes);
        Assert.Contains("missing-pages", codes);
        Assert.Contains("authenticity-indicator", codes);
        Assert.False(flawed.GetProperty("assertions").GetProperty("sourceVerified").GetBoolean());

        var clean = await (await hub.PostAsJsonAsync("/api/traveller/financial/documents", new { fileName = "statement.pdf", mediaType = "application/pdf", contentBase64 = pdf }, ct)).Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.Empty(clean.GetProperty("issues").EnumerateArray());
        Assert.True(clean.GetProperty("assertions").GetProperty("recurringIncome").GetBoolean());

        await TravellerFlow.ApplyAndPayAsync(hub, sim, ["SA", "AE"], ct);
        var sa = await TravellerFlow.SignedInAsync(stack, "SA", "officer@sa.vnti.test");
        var saCase = await PilotStack.WaitForAsync(() => sa.GetFromJsonAsync<JsonElement>("/api/countries/SA/applications?status=UnderReview", ct), q => q.GetArrayLength() == 1, "SA review queue");
        var detail = await sa.GetFromJsonAsync<JsonElement>($"/api/countries/SA/applications/{saCase[0].GetProperty("id").GetGuid()}", ct);
        var financial = detail.GetProperty("package").GetProperty("financial");
        Assert.True(financial.GetProperty("averageBalance").GetDecimal() > 0);
        Assert.Contains("financial.balances", detail.GetProperty("package").GetProperty("disclosedFields").EnumerateArray().Select(f => f.GetString()));
        var finding = detail.GetProperty("findings").EnumerateArray().Single(f => f.GetProperty("ruleId").GetString() == "funds-evidence");
        Assert.Equal("Satisfied", finding.GetProperty("outcome").GetString());
        Assert.Contains("authenticity not established", finding.GetProperty("explanation").GetString(), StringComparison.Ordinal);

        // AE's product does not ask for financial evidence, so nothing financial travels there.
        var drafts = await TravellerFlow.WaitForStatusAsync(hub, "AE", "Granted", ct);
        var ae = await TravellerFlow.SignedInAsync(stack, "AE", "supervisor@ae.vnti.test");
        var aeApplications = await ae.GetFromJsonAsync<JsonElement>("/api/countries/AE/applications", ct);
        var aeDetail = await ae.GetFromJsonAsync<JsonElement>($"/api/countries/AE/applications/{aeApplications[0].GetProperty("id").GetGuid()}", ct);
        Assert.Equal(JsonValueKind.Null, aeDetail.GetProperty("package").GetProperty("financial").ValueKind);
        Assert.NotEmpty(drafts);
    }
}
