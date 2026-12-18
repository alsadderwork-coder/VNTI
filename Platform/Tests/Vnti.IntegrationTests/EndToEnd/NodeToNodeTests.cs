using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// ADR-031, no central hub: each member country runs its travellers' home service; a destination node answers the home
/// service that sent the application. ADR-030: who may register where, and the vetting country travels with the evidence.
/// </summary>
public sealed class NodeToNodeTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Each_home_serves_its_own_travellers_and_the_destination_answers_the_home_that_sent()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var sim = stack.Client("simulators");
        var jmHome = stack.Client("home-jm");
        var ttHome = stack.Client("home-tt");
        await PilotStack.WaitForAsync(() => ttHome.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "TT home catalogue");
        await PilotStack.WaitForAsync(() => jmHome.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "JM home catalogue");
        await PilotStack.WaitForAsync(
            () => jmHome.GetFromJsonAsync<JsonElement>("/country-profiles", ct),
            p => p.EnumerateArray().Any(c => c.GetProperty("country").GetString() == "TT" && c.GetProperty("nationalityCode").GetString() == "TTO"),
            "TT profile with its nationality code at the JM home");

        // A member's national registers with their own country's service, not another member's.
        PilotStack.UseToken(jmHome, await TravellerFlow.RegisterAndSignInAsync(jmHome, sim, $"n2n-wrong-{Guid.NewGuid():N}@example.test", ct));
        var wrongHome = await jmHome.PutAsJsonAsync("/api/traveller/profile/personal", new { givenNames = "Hessa", surname = "Synthetic", dateOfBirth = "1990-01-01", nationality = "TTO" }, ct);
        Assert.Equal(HttpStatusCode.BadRequest, wrongHome.StatusCode);
        Assert.Contains("own country", await wrongHome.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);

        // ADR-063 (walkthrough item 15): a non-member national is no longer asked about visits; without a residence permit
        // the basis is derived (first visit, partially verified, until a border confirms them in person).
        var undeclared = await jmHome.PutAsJsonAsync("/api/traveller/profile/personal", new { givenNames = "Rana", surname = "Synthetic", dateOfBirth = "1990-01-01", nationality = "JOR" }, ct);
        Assert.Equal(HttpStatusCode.NoContent, undeclared.StatusCode);
        Assert.Equal("firstVisit", (await jmHome.GetFromJsonAsync<JsonElement>("/api/traveller/profile", ct)).GetProperty("vettingBasis").GetString());

        // An TT national at the TT home service applies to JM; JM's status reaches the TT home, not JM's.
        PilotStack.UseToken(ttHome, await TravellerFlow.RegisterAndSignInAsync(ttHome, sim, $"n2n-tt-{Guid.NewGuid():N}@example.test", ct));
        await TravellerFlow.ActivateProfileAsync(ttHome, "Hessa", $"Home{Guid.NewGuid():N}"[..12], $"TT{Random.Shared.Next(1000000, 9999999)}", ct, nationality: "TTO");
        Assert.Equal("Active", (await ttHome.GetFromJsonAsync<JsonElement>("/api/traveller/profile", ct)).GetProperty("status").GetString());
        await TravellerFlow.ApplyAndPayAsync(ttHome, sim, ["JM"], ct);
        await TravellerFlow.WaitForStatusAsync(ttHome, "JM", "InAssessment", ct);

        var jmNode = await TravellerFlow.SignedInAsync(stack, "JM", "officer@jm.vnti.test");
        var queue = await PilotStack.WaitForAsync(() => jmNode.GetFromJsonAsync<JsonElement>("/api/countries/JM/applications?status=UnderReview", ct), q => q.GetArrayLength() == 1, "JM review queue");
        var detail = await jmNode.GetFromJsonAsync<JsonElement>($"/api/countries/JM/applications/{queue[0].GetProperty("id").GetGuid()}", ct);
        var faceMatch = detail.GetProperty("package").GetProperty("evidence").EnumerateArray().Single(e => e.GetProperty("kind").GetString() == "FaceMatch");
        Assert.Equal(("TT", "home"), (faceMatch.GetProperty("vettingCountry").GetString(), faceMatch.GetProperty("vettingBasis").GetString()));

        var caseId = queue[0].GetProperty("id").GetGuid();
        (await jmNode.PostAsync($"/api/countries/JM/applications/{caseId}/claim", null, ct)).EnsureSuccessStatusCode();
        (await jmNode.PostAsJsonAsync($"/api/countries/JM/applications/{caseId}/decision", new { outcome = "Grant", reasonCode = "criteria-met" }, ct)).EnsureSuccessStatusCode();
        await TravellerFlow.WaitForStatusAsync(ttHome, "JM", "Granted", ct);

        // The JM home service never saw this traveller.
        var jmReviewer = stack.Client("home-jm");
        PilotStack.UseToken(jmReviewer, await PilotStack.SignInAsync(jmReviewer, "/auth/v1/platform/login", "reviewer@platform.vnti.test", PilotStack.Password));
        Assert.Equal(0, (await jmReviewer.GetFromJsonAsync<JsonElement>("/api/platform/duplicates", ct)).GetArrayLength());
    }
}
