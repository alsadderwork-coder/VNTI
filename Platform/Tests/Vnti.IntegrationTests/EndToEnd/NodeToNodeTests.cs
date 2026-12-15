using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// ADR-031, no Hub: each member country runs its travellers' home service; a destination node answers the home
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
        var saHome = stack.Client("home-sa");
        var aeHome = stack.Client("home-ae");
        await PilotStack.WaitForAsync(() => aeHome.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "AE home catalogue");
        await PilotStack.WaitForAsync(() => saHome.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "SA home catalogue");
        await PilotStack.WaitForAsync(
            () => saHome.GetFromJsonAsync<JsonElement>("/country-profiles", ct),
            p => p.EnumerateArray().Any(c => c.GetProperty("country").GetString() == "AE" && c.GetProperty("nationalityCode").GetString() == "ARE"),
            "AE profile with its nationality code at the SA home");

        // A member's national registers with their own country's service, not another member's.
        PilotStack.UseToken(saHome, await TravellerFlow.RegisterAndSignInAsync(saHome, sim, $"n2n-wrong-{Guid.NewGuid():N}@example.test", ct));
        var wrongHome = await saHome.PutAsJsonAsync("/api/traveller/profile/personal", new { givenNames = "Hessa", surname = "Synthetic", dateOfBirth = "1990-01-01", nationality = "ARE" }, ct);
        Assert.Equal(HttpStatusCode.BadRequest, wrongHome.StatusCode);
        Assert.Contains("own country", await wrongHome.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);

        // A non-member national must declare that this member is the one they visited last; no proof is asked.
        var undeclared = await saHome.PutAsJsonAsync("/api/traveller/profile/personal", new { givenNames = "Rana", surname = "Synthetic", dateOfBirth = "1990-01-01", nationality = "JOR" }, ct);
        Assert.Equal(HttpStatusCode.BadRequest, undeclared.StatusCode);
        Assert.Contains("visited last", await undeclared.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);

        // An AE national at the AE home service applies to SA; SA's status reaches the AE home, not SA's.
        PilotStack.UseToken(aeHome, await TravellerFlow.RegisterAndSignInAsync(aeHome, sim, $"n2n-ae-{Guid.NewGuid():N}@example.test", ct));
        await TravellerFlow.ActivateProfileAsync(aeHome, "Hessa", $"Home{Guid.NewGuid():N}"[..12], $"AE{Random.Shared.Next(1000000, 9999999)}", ct, nationality: "ARE");
        Assert.Equal("Active", (await aeHome.GetFromJsonAsync<JsonElement>("/api/traveller/profile", ct)).GetProperty("status").GetString());
        await TravellerFlow.ApplyAndPayAsync(aeHome, sim, ["SA"], ct);
        await TravellerFlow.WaitForStatusAsync(aeHome, "SA", "InAssessment", ct);

        var saNode = await TravellerFlow.SignedInAsync(stack, "SA", "officer@sa.vnti.test");
        var queue = await PilotStack.WaitForAsync(() => saNode.GetFromJsonAsync<JsonElement>("/api/countries/SA/applications?status=UnderReview", ct), q => q.GetArrayLength() == 1, "SA review queue");
        var detail = await saNode.GetFromJsonAsync<JsonElement>($"/api/countries/SA/applications/{queue[0].GetProperty("id").GetGuid()}", ct);
        var faceMatch = detail.GetProperty("package").GetProperty("evidence").EnumerateArray().Single(e => e.GetProperty("kind").GetString() == "FaceMatch");
        Assert.Equal(("AE", "home"), (faceMatch.GetProperty("vettingCountry").GetString(), faceMatch.GetProperty("vettingBasis").GetString()));

        var caseId = queue[0].GetProperty("id").GetGuid();
        (await saNode.PostAsync($"/api/countries/SA/applications/{caseId}/claim", null, ct)).EnsureSuccessStatusCode();
        (await saNode.PostAsJsonAsync($"/api/countries/SA/applications/{caseId}/decision", new { outcome = "Grant", reasonCode = "criteria-met" }, ct)).EnsureSuccessStatusCode();
        await TravellerFlow.WaitForStatusAsync(aeHome, "SA", "Granted", ct);

        // The SA home service never saw this traveller.
        var saReviewer = stack.Client("home-sa");
        PilotStack.UseToken(saReviewer, await PilotStack.SignInAsync(saReviewer, "/auth/v1/platform/login", "reviewer@platform.vnti.test", PilotStack.Password));
        Assert.Equal(0, (await saReviewer.GetFromJsonAsync<JsonElement>("/api/platform/duplicates", ct)).GetArrayLength());
    }
}
