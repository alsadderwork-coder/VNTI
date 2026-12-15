using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// ADR-041: the traveller declares a trip under a granted authorisation; the destination checks its own record,
/// reopens the run at the trip entry, consults the issuer (the traveller's home service), re-screens and re-assesses,
/// and answers clear or action needed. A second trip queues behind the first. Synthetic data only.
/// </summary>
public sealed class TripTests(PostgresFixture postgres)
{
    [Fact]
    public async Task A_declared_trip_runs_the_trip_path_consults_the_issuer_and_is_answered()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var home = stack.Client("home");
        var sim = stack.Client("simulators");
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");

        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, sim, $"trip-{Guid.NewGuid():N}@example.test", ct));
        await TravellerFlow.ActivateProfileAsync(home, "Leah", $"Trip{Guid.NewGuid():N}"[..12], $"TR{Random.Shared.Next(1000000, 9999999)}", ct);
        await TravellerFlow.ApplyAndPayAsync(home, sim, ["JM"], ct);
        var draftId = (await home.GetFromJsonAsync<JsonElement>("/api/traveller/applications", ct)).EnumerateArray().Single(a => a.GetProperty("destination").GetString() == "JM").GetProperty("id").GetGuid();
        var arrival = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(10);

        // Only under a granted authorisation.
        var early = await home.PostAsJsonAsync("/api/traveller/trips", new { draftId, mode = "air", carrier = "BW", serviceNumber = "BW414", arrivalDate = arrival, bookingReference = "XYZ123" }, ct);
        Assert.Equal(HttpStatusCode.Conflict, early.StatusCode);

        var officer = await TravellerFlow.SignedInAsync(stack, "JM", "officer@jm.vnti.test");
        var cases = await PilotStack.WaitForAsync(() => officer.GetFromJsonAsync<JsonElement>("/api/countries/JM/applications?status=UnderReview", ct), q => q.GetArrayLength() == 1, "JM case under review");
        var caseId = cases[0].GetProperty("id").GetGuid();
        (await officer.PostAsync($"/api/countries/JM/applications/{caseId}/claim", null, ct)).EnsureSuccessStatusCode();
        (await officer.PostAsJsonAsync($"/api/countries/JM/applications/{caseId}/decision", new { outcome = "Grant", reasonCode = "criteria-met", reasonText = (string?)null }, ct)).EnsureSuccessStatusCode();
        await TravellerFlow.WaitForStatusAsync(home, "JM", "Granted", ct);
        await PilotStack.WaitForAsync(
            () => officer.GetFromJsonAsync<JsonElement>($"/api/countries/JM/applications/{caseId}", ct),
            d => d.GetProperty("checks").EnumerateArray().Any(c => c.GetProperty("checkKind").GetString() == "cardIssuance"),
            "application run ended");

        // Bad input is refused.
        Assert.Equal(HttpStatusCode.BadRequest, (await home.PostAsJsonAsync("/api/traveller/trips", new { draftId, mode = "rocket", arrivalDate = arrival }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await home.PostAsJsonAsync("/api/traveller/trips", new { draftId, mode = "air", arrivalDate = arrival.AddDays(-20) }, ct)).StatusCode);

        // Two trips: the second queues behind the first; both are answered.
        var first = await home.PostAsJsonAsync("/api/traveller/trips", new { draftId, mode = "air", carrier = "BW", serviceNumber = "BW414", arrivalDate = arrival, bookingReference = "XYZ123" }, ct);
        Assert.True(first.IsSuccessStatusCode, await first.Content.ReadAsStringAsync(ct));
        Assert.Equal("checking", (await first.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("status").GetString());
        (await home.PostAsJsonAsync("/api/traveller/trips", new { draftId, mode = "sea", carrier = "Island ferry", arrivalDate = arrival.AddDays(30) }, ct)).EnsureSuccessStatusCode();

        var trips = await PilotStack.WaitForAsync(
            () => home.GetFromJsonAsync<JsonElement>("/api/traveller/trips", ct),
            t => t.GetArrayLength() == 2 && t.EnumerateArray().All(x => x.GetProperty("status").GetString() != "checking"),
            "both trips answered");
        foreach (var trip in trips.EnumerateArray())
        {
            Assert.True(trip.GetProperty("status").GetString() == "clear", trip.ToString());
            Assert.Equal(0, trip.GetProperty("reasons").GetArrayLength());
        }

        // The destination sees the checks, the issuer's answer and a fresh assessment round; the booking reference never reached it.
        var checks = await officer.GetFromJsonAsync<JsonElement>($"/api/countries/JM/applications/{caseId}/trips", ct);
        Assert.Equal(2, checks.GetArrayLength());
        Assert.All(checks.EnumerateArray(), c => Assert.Equal("Clear", c.GetProperty("status").GetString()));
        Assert.DoesNotContain("XYZ123", checks.ToString(), StringComparison.Ordinal);
        var detail = await officer.GetFromJsonAsync<JsonElement>($"/api/countries/JM/applications/{caseId}", ct);
        Assert.Equal(2, detail.GetProperty("checks").EnumerateArray().Count(c => c.GetProperty("checkKind").GetString() == "consultIssuer" && c.GetProperty("resultCode").GetString() == "passed"));

        // A removed trip leaves the list.
        var removed = trips[0].GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.NoContent, (await home.DeleteAsync($"/api/traveller/trips/{removed}", ct)).StatusCode);
        Assert.Equal(1, (await home.GetFromJsonAsync<JsonElement>("/api/traveller/trips", ct)).GetArrayLength());
    }
}
