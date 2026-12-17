using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Vnti.Infra.EventHandlers;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Assessments;
using Vnti.Infra.Services.Authorisations;
using Vnti.Infra.Services.Catalogue;
using Vnti.Infra.Services.Exchange;
using Vnti.Infra.Services.Integrations;
using Vnti.Infra.Services.Movement;
using Vnti.Infra.Services.Notifications;
using Vnti.Infra.Services.Payments;
using Vnti.Infra.Services.Reporting;
using Vnti.Infra.Services.Scheduling;
using Vnti.Infra.Services.Trips;
using Vnti.Infra.Services.Wallet;
using Vnti.Infra.Settings;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// ADR-034: a first-time visitor from a non-member country applies, the destination verifies them with its own
/// provider as a step of its workflow, the grant carries the lower assurance level (no fast-track lanes), and the first
/// recorded entry upgrades them to a visited traveller. Synthetic data only.
/// </summary>
public sealed class FirstVisitTests(PostgresFixture postgres)
{
    [Fact]
    public async Task A_first_time_visitor_is_verified_by_the_destinations_workflow_step_and_upgraded_at_first_entry()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var home = stack.Client("home");
        var sim = stack.Client("simulators");
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");

        // A Kenyan national who has never visited a member registers with Jamaica, the member they will visit first.
        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, sim, $"first-{Guid.NewGuid():N}@example.test", ct));
        var passport = $"FV{Random.Shared.Next(1000000, 9999999)}";
        var neither = await home.PutAsJsonAsync("/api/traveller/profile/personal", new { givenNames = "Wanjiru", surname = "Firstvisit", dateOfBirth = "1993-04-04", nationality = "KEN" }, ct);
        Assert.Equal(HttpStatusCode.BadRequest, neither.StatusCode);
        (await home.PutAsJsonAsync("/api/traveller/profile/personal", new { firstVisit = true, givenNames = "Wanjiru", surname = "Firstvisit", dateOfBirth = "1993-04-04", nationality = "KEN" }, ct)).EnsureSuccessStatusCode();
        (await home.PostAsJsonAsync("/api/traveller/profile/documents", new { documentType = "P", issuingCountry = "KEN", number = passport, expiresOn = "2034-01-01" }, ct)).EnsureSuccessStatusCode();
        (await home.PostAsJsonAsync("/api/traveller/profile/verify-identity", new { faceToken = $"face-{Guid.NewGuid():N}" }, ct)).EnsureSuccessStatusCode();
        Assert.Equal("firstVisit", (await home.GetFromJsonAsync<JsonElement>("/api/traveller/profile", ct)).GetProperty("vettingBasis").GetString());

        // JM's workflow branches on firstVisit to its destination identity step, which waits for the traveller.
        await TravellerFlow.ApplyAndPayAsync(home, sim, ["JM"], ct);
        var drafts = await PilotStack.WaitForAsync(
            async () => (await home.GetFromJsonAsync<JsonElement>("/api/traveller/applications", ct)).EnumerateArray().ToList(),
            d => d.Any(x => x.GetProperty("destination").GetString() == "JM" && x.TryGetProperty("identityCheckUrl", out var url) && url.ValueKind == JsonValueKind.String),
            "identity session link");
        var sessionId = drafts.Single(x => x.GetProperty("destination").GetString() == "JM").GetProperty("identityCheckUrl").GetString()!.Split('/').Last();
        var officer = await TravellerFlow.SignedInAsync(stack, "JM", "officer@jm.vnti.test");
        Assert.Equal(0, (await officer.GetFromJsonAsync<JsonElement>("/api/countries/JM/applications?status=UnderReview", ct)).GetArrayLength());

        // A forged result is refused; the provider's signed result continues the run.
        var forged = await stack.IntegrationClient("JM").PostAsJsonAsync("/identity/v1/sessions/result", new { reference = "x", sessionId, checks = Array.Empty<object>() }, ct);
        Assert.Equal(HttpStatusCode.Unauthorized, forged.StatusCode);
        var completed = await sim.PostAsync($"/identity/v1/sessions/{sessionId}/complete?outcome=passed", null, ct);
        Assert.Equal(200, (await completed.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("callbackStatus").GetInt32());
        await PilotStack.WaitForAsync(
            async () => (await home.GetFromJsonAsync<JsonElement>("/api/traveller/applications", ct)).EnumerateArray().Single(x => x.GetProperty("destination").GetString() == "JM"),
            d => !d.TryGetProperty("identityCheckUrl", out var url) || url.ValueKind == JsonValueKind.Null,
            "identity link cleared");

        var cases = await PilotStack.WaitForAsync(() => officer.GetFromJsonAsync<JsonElement>("/api/countries/JM/applications?status=UnderReview", ct), q => q.GetArrayLength() == 1, "JM case under review");
        var caseId = cases[0].GetProperty("id").GetGuid();
        var detail = await officer.GetFromJsonAsync<JsonElement>($"/api/countries/JM/applications/{caseId}", ct);
        Assert.Contains("destinationIdentity", detail.GetRawText(), StringComparison.Ordinal);
        Assert.Equal("firstVisit", detail.GetProperty("package").GetProperty("applicant").GetProperty("vettingBasis").GetString());
        (await officer.PostAsync($"/api/countries/JM/applications/{caseId}/claim", null, ct)).EnsureSuccessStatusCode();
        (await officer.PostAsJsonAsync($"/api/countries/JM/applications/{caseId}/decision", new { outcome = "Grant", reasonCode = "criteria-met", reasonText = (string?)null }, ct)).EnsureSuccessStatusCode();
        await TravellerFlow.WaitForStatusAsync(home, "JM", "Granted", ct);

        // Lower assurance: authorised, but no fast-track lanes even though JM's product offers them; first arrival flagged.
        var first = await CheckAsync(sim, passport, ct);
        Assert.Equal("authorised", first.GetProperty("result").GetString());
        Assert.False(first.GetProperty("fastTrack").GetBoolean());
        Assert.True(first.GetProperty("firstVisit").GetBoolean());

        // The JM border records the entry: the authorisation is no longer a first visit, and the traveller is now a visited one.
        (await sim.PostAsJsonAsync("/border/v1/JM/crossings", new { documentNumber = passport, issuingCountry = "KEN", direction = "Entry", at = DateTimeOffset.UtcNow.AddMinutes(-5), eventId = $"fv-{Guid.NewGuid():N}", timeZone = "America/Jamaica" }, ct)).EnsureSuccessStatusCode();
        Assert.False((await CheckAsync(sim, passport, ct)).GetProperty("firstVisit").GetBoolean());
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/api/traveller/profile", ct), p => p.GetProperty("vettingBasis").GetString() == "visited", "upgraded to visited");
    }

    [Fact]
    public async Task A_country_that_does_not_accept_first_time_visitors_refuses_them_at_intake()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var tt = stack.Client("home-tt");
        var sim = stack.Client("simulators");
        await PilotStack.WaitForAsync(() => tt.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");
        foreach (var settings in stack.NodeSettings("TT"))
        {
            settings.Programme.FirstVisit.Accept = false;
        }

        PilotStack.UseToken(tt, await TravellerFlow.RegisterAndSignInAsync(tt, sim, $"first-no-{Guid.NewGuid():N}@example.test", ct));
        (await tt.PutAsJsonAsync("/api/traveller/profile/personal", new { firstVisit = true, givenNames = "Ama", surname = "Notyet", dateOfBirth = "1990-02-02", nationality = "GHA" }, ct)).EnsureSuccessStatusCode();
        (await tt.PostAsJsonAsync("/api/traveller/profile/documents", new { documentType = "P", issuingCountry = "GHA", number = $"NY{Random.Shared.Next(1000000, 9999999)}", expiresOn = "2034-01-01" }, ct)).EnsureSuccessStatusCode();
        (await tt.PostAsJsonAsync("/api/traveller/profile/verify-identity", new { faceToken = $"face-{Guid.NewGuid():N}" }, ct)).EnsureSuccessStatusCode();
        (await tt.PostAsJsonAsync("/api/traveller/submissions", new { consentGiven = true, items = new[] { new { destination = "TT", productCode = "TT-PRECLEARANCE", expedited = false, answers = TravellerFlow.Answers } } }, ct)).EnsureSuccessStatusCode();
        var drafts = await TravellerFlow.WaitForStatusAsync(tt, "TT", "NotAccepted", ct);
        Assert.Contains("first-time visitors", drafts.Single(d => d.GetProperty("destination").GetString() == "TT").GetRawText(), StringComparison.Ordinal);
    }

    private static async Task<JsonElement> CheckAsync(HttpClient sim, string number, CancellationToken ct)
    {
        using var response = await sim.PostAsJsonAsync("/verifier/v1/check", new { clientId = "border-jm", documentNumber = number, issuingCountry = "KEN" }, ct);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(ct));
        return await response.Content.ReadFromJsonAsync<JsonElement>(ct);
    }
}
