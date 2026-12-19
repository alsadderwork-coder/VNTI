using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// ADR-069: each country keeps several named risk matrices. The seed publishes TT's STANDARD, NON-MEMBER and CARICOM
/// matrices; a new matrix is published only by a second supervisor; a service version that names an unpublished
/// matrix cannot be submitted.
/// </summary>
public sealed class RiskMatrixLibraryTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Matrices_are_seeded_published_with_dual_control_and_checked_when_a_service_is_submitted()
    {
        await using var stack = await PilotStack.StartAsync(postgres, (_, builder) => builder.UseSetting("Seed:CountryPack", "true"));
        var ct = TestContext.Current.CancellationToken;
        var supervisor = await TravellerFlow.SignedInAsync(stack, "TT", "supervisor@tt.vnti.test");
        var second = await TravellerFlow.SignedInAsync(stack, "TT", "supervisor2@tt.vnti.test");

        var library = await PilotStack.WaitForAsync(() => supervisor.GetFromJsonAsync<JsonElement>("/api/countries/TT/workflow/risk-matrices", ct),
            l => l.GetProperty("published").GetArrayLength() == 3, "TT's seeded matrices");
        Assert.Equal(["CARICOM", "NON-MEMBER", "STANDARD"], library.GetProperty("published").EnumerateArray().Select(m => m.GetProperty("code").GetString()!).Order(StringComparer.Ordinal));
        var catalogue = await supervisor.GetFromJsonAsync<JsonElement>("/api/countries/TT/workflow/catalogue", ct);
        Assert.Equal(3, catalogue.GetProperty("riskMatrices").GetArrayLength());

        // A new matrix: draft, submit, the submitter cannot publish it, a second supervisor does.
        var body = new
        {
            name = new Dictionary<string, string> { ["en"] = "Students", ["ar"] = "الطلاب" },
            description = "Synthetic",
            matrix = new
            {
                criteria = new[] { new { id = "young", name = "Under 21", axis = "likelihood", score = 2, when = new { combine = "and", rules = new[] { new { field = "applicant.age", @operator = "lessThan", value = "21" } } } } },
                mediumFrom = 5, highFrom = 10, criticalFrom = 17, size = 5,
            },
        };
        var created = await (await supervisor.PostAsJsonAsync("/api/countries/TT/workflow/risk-matrices", new { code = "STUDENTS", body }, ct)).Content.ReadFromJsonAsync<JsonElement>(ct);
        var id = created.GetProperty("id").GetGuid();
        Assert.Equal(1, created.GetProperty("versionNumber").GetInt32());
        (await supervisor.PostAsJsonAsync($"/api/countries/TT/workflow/risk-matrices/{id}/submit", new { note = "Student travellers" }, ct)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await supervisor.PostAsync($"/api/countries/TT/workflow/risk-matrices/{id}/approve", null, ct)).StatusCode);
        (await second.PostAsync($"/api/countries/TT/workflow/risk-matrices/{id}/approve", null, ct)).EnsureSuccessStatusCode();

        // A draft service whose risk step names a matrix that does not exist cannot be validated clean.
        var products = await supervisor.GetFromJsonAsync<JsonElement>("/api/countries/TT/products", ct);
        var definition = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(products.EnumerateArray().First(p => p.GetProperty("productCode").GetString() == "TT-PRECLEARANCE").GetProperty("definitionJson").GetString()!)!;
        var steps = definition["workflow"].GetProperty("steps").EnumerateArray().Select(s => JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(s.GetRawText())!).ToList();
        foreach (var step in steps.Where(s => s.TryGetValue("riskMatrix", out var m) && m.GetString() == "STANDARD"))
        {
            step["riskMatrix"] = JsonSerializer.SerializeToElement("MISSING");
            step.Remove("riskMatrixVersion");
            step.Remove("riskSnapshot");
        }

        definition["workflow"] = JsonSerializer.SerializeToElement(new { steps });
        var check = await (await supervisor.PostAsJsonAsync("/api/countries/TT/workflow/validate", new { definition }, ct)).Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.Contains("risk matrix 'MISSING'", check.GetRawText(), StringComparison.Ordinal);
    }
}
