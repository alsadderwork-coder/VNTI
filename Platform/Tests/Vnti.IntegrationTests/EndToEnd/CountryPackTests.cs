using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// ADR-042: with Seed:CountryPack the node also publishes its country pack (products with lookups, translations and
/// templates in the country's languages); the home enforces lookup choices before anything reaches the node.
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

        // JM: main product + visa prior to arrival + transit visa; TT: main product + eVisa.
        var catalogue = await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 5, "catalogue with country packs");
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
