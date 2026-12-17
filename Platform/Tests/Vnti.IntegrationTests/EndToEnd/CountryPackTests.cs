using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// ADR-042: with Seed:CountryPack the node also publishes its country pack (home approval, settings and templates in
/// the country's languages). ADR-053: the demo seeds one service per country; a country can still publish more, here
/// Jamaica's visa from the examples, and the home enforces its lookup choices before anything reaches the node.
/// </summary>
public sealed class CountryPackTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Country_packs_publish_products_and_templates_and_the_home_refuses_unknown_choices()
    {
        await using var stack = await PilotStack.StartAsync(postgres, (country, builder) =>
        {
            builder.UseSetting("Seed:CountryPack", "true");
            builder.UseSetting("Workflow:Connections:national-register:BaseUrl", $"http://simulators/national/v1/{country}/");
            builder.UseSetting("Workflow:AllowedHosts:0", "simulators");
        });
        var ct = TestContext.Current.CancellationToken;
        var home = stack.Client("home");
        var sim = stack.Client("simulators");

        // ADR-053: one pre-clearance per country.
        var catalogue = await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue with one service per country");
        Assert.Equal(["JM-PRECLEARANCE", "TT-PRECLEARANCE"], catalogue.EnumerateArray().Select(p => p.GetProperty("productCode").GetString()).Order().ToArray());

        // Jamaica publishes its visa prior to arrival from the examples (two supervisors).
        using (var examples = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Data", "Examples", "JM.ExtraProducts.json"), ct)))
        {
            var example = examples.RootElement.GetProperty("products").EnumerateArray().Single(p => p.GetProperty("productCode").GetString() == "JM-VISA-PTA");
            var jm = await TravellerFlow.SignedInAsync(stack, "JM", "supervisor@jm.vnti.test");
            var created = await jm.PostAsJsonAsync("/api/countries/JM/products", new { productCode = "JM-VISA-PTA", name = example.GetProperty("name").GetString(), definition = JsonNode.Parse(example.GetProperty("definition").GetRawText()) }, ct);
            Assert.True(created.IsSuccessStatusCode, await created.Content.ReadAsStringAsync(ct));
            var draftId = (await created.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("id").GetGuid();
            (await jm.PostAsJsonAsync($"/api/countries/JM/products/{draftId}/publish", new { changeNote = "Integration test: example product" }, ct)).EnsureSuccessStatusCode();
            var second = await TravellerFlow.SignedInAsync(stack, "JM", "supervisor2@jm.vnti.test");
            (await second.PostAsync($"/api/countries/JM/products/{draftId}/approve", null, ct)).EnsureSuccessStatusCode();
        }

        catalogue = await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 3, "catalogue with the published example");
        var visa = catalogue.EnumerateArray().First(p => p.GetProperty("productCode").GetString() == "JM-VISA-PTA").GetProperty("publication");
        Assert.Contains(visa.GetProperty("lookups").GetProperty("ports").EnumerateArray(), o => o.GetProperty("code").GetString() == "mbj");
        Assert.Equal("Motif du voyage", visa.GetProperty("questions")[0].GetProperty("labels").GetProperty("fr").GetString());

        var supervisor = await TravellerFlow.SignedInAsync(stack, "TT", "supervisor@tt.vnti.test");
        var templates = await supervisor.GetFromJsonAsync<JsonElement>("/api/countries/TT/notification-templates", ct);
        Assert.Contains(templates.GetProperty("current").EnumerateArray(), t => t.GetProperty("language").GetString() == "ht" && t.GetProperty("eventKey").GetString() == "Granted");

        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, sim, $"pack-{Guid.NewGuid():N}@example.test", ct));
        await TravellerFlow.ActivateProfileAsync(home, "Lena", $"Pack{Guid.NewGuid():N}"[..12], $"PK{Random.Shared.Next(1000000, 9999999)}", ct);
        var answers = new Dictionary<string, string> { ["purpose"] = "Holiday", ["arrivalDate"] = DateTime.UtcNow.AddDays(30).ToString("yyyy-MM-dd"), ["stayDays"] = "10", ["funds"] = "3000", ["portOfEntry"] = "kin" };
        object Submission() => new { consentGiven = true, items = new[] { new { destination = "JM", productCode = "JM-VISA-PTA", expedited = false, answers } } };

        var refused = await home.PostAsJsonAsync("/api/traveller/submissions", Submission(), ct);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        var problem = await refused.Content.ReadAsStringAsync(ct);
        Assert.True(problem.Contains("Purpose of travel", StringComparison.Ordinal), problem);

        // A listed choice passes the answers check; the visa's required documents are the next thing the home asks for.
        answers["purpose"] = "tourism";
        var next = await home.PostAsJsonAsync("/api/traveller/submissions", Submission(), ct);
        var detail = await next.Content.ReadAsStringAsync(ct);
        Assert.Equal(HttpStatusCode.BadRequest, next.StatusCode);
        Assert.True(detail.Contains("\"attachments\"", StringComparison.Ordinal) && detail.Contains("Return or onward ticket", StringComparison.Ordinal), detail);
    }
}
