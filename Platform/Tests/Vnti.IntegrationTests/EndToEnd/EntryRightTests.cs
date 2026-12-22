using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// ADR-074: the traveller pays one application fee to the country that hosts the profile; at trip time a nationality
/// that needs a visa buys an entry right, which the destination issues through its own eVisa system (simulated). Trip
/// clearance waits for an issued right; each border entry uses one entry. Synthetic data only: JM's entry types for
/// JOR nationals are demo values, not Jamaica's visa policy.
/// </summary>
public sealed class EntryRightTests(PostgresFixture postgres)
{
    [Fact]
    public async Task A_visa_national_buys_an_entry_right_before_trip_clearance_and_an_entry_uses_it()
    {
        // The country pack publishes JM's home approval, whose fee JM charges as the country hosting this visitor's profile.
        await using var stack = await PilotStack.StartAsync(postgres, (_, builder) => builder.UseSetting("Seed:CountryPack", "true"));
        var ct = TestContext.Current.CancellationToken;
        var home = stack.Client("home");
        var sim = stack.Client("simulators");
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");

        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, sim, $"entry-{Guid.NewGuid():N}@example.test", ct));
        var passport = $"ER{Random.Shared.Next(1000000, 9999999)}";
        await TravellerFlow.ActivateProfileAsync(home, "Rana", $"Entry{Guid.NewGuid():N}"[..12], passport, ct);

        // JM's pre-clearance is free; as the country hosting this visitor's profile it charges its application fee once.
        await TravellerFlow.ApplyAndPayAsync(home, sim, ["JM"], ct, payments: 1);
        var draft = (await home.GetFromJsonAsync<JsonElement>("/api/traveller/applications", ct)).EnumerateArray().Single(a => a.GetProperty("destination").GetString() == "JM");
        Assert.Contains(draft.GetProperty("quote").GetProperty("lines").EnumerateArray(), l => l.GetProperty("code").GetString() == "application" && l.GetProperty("amount").GetDecimal() == 300m);
        var draftId = draft.GetProperty("id").GetGuid();
        await GrantAsync(stack, home, ct);

        var submission = (await home.GetFromJsonAsync<JsonElement>("/api/traveller/submissions", ct)).EnumerateArray().First();
        Assert.Equal("Completed", submission.GetProperty("main").GetString());
        Assert.Equal("Approved", submission.GetProperty("subStatus").GetString());

        // Get clearance offers JM's entry types to a JOR national and refuses the trip until one is issued.
        var option = (await home.GetFromJsonAsync<JsonElement>("/api/traveller/trips/options", ct)).EnumerateArray().Single(o => o.GetProperty("draftId").GetGuid() == draftId);
        Assert.False(option.GetProperty("entryRightReady").GetBoolean());
        Assert.Equal(["tourist-30", "business-multi"], option.GetProperty("entryTypes").EnumerateArray().Select(e => e.GetProperty("code").GetString()).ToArray());
        var departure = DateTimeOffset.UtcNow.AddHours(3);
        object Trip() => new { draftId, mode = "air", arrivalDate = DateOnly.FromDateTime(departure.UtcDateTime), departureAt = departure, purpose = "business", stayDays = 7, faceToken = $"face-{Guid.NewGuid():N}" };
        var refused = await home.PostAsJsonAsync("/api/traveller/trips", Trip(), ct);
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Contains("entry-right-required", await refused.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.BadRequest, (await home.PostAsJsonAsync("/api/traveller/entry-rights", new { draftId, typeCode = "diplomatic" }, ct)).StatusCode);

        // The traveller picks tourist-30; JM answers with its own checkout; a second request for the same type is refused.
        (await home.PostAsJsonAsync("/api/traveller/entry-rights", new { draftId, typeCode = "tourist-30" }, ct)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await home.PostAsJsonAsync("/api/traveller/entry-rights", new { draftId, typeCode = "tourist-30" }, ct)).StatusCode);
        var due = await WaitForRightAsync(home, "payment-required", ct);
        Assert.Equal(15500m, due.GetProperty("quote").GetProperty("total").GetDecimal());
        Assert.Equal("JMD", due.GetProperty("quote").GetProperty("currency").GetString());
        var checkoutId = due.GetProperty("checkoutUrl").GetString()!.Split('/').Last();
        (await sim.PostAsync($"/payments/v1/checkouts/{checkoutId}/complete?outcome=paid", null, ct)).EnsureSuccessStatusCode();

        // Paid: JM's eVisa system issues it; the trip clearance is now accepted.
        var issued = await WaitForRightAsync(home, "issued", ct);
        Assert.StartsWith("JM-EV-", issued.GetProperty("number").GetString(), StringComparison.Ordinal);
        Assert.False(string.IsNullOrEmpty(issued.GetProperty("evisaReference").GetString()));
        Assert.Equal(1, issued.GetProperty("entriesAllowed").GetInt32());
        Assert.Equal(0, issued.GetProperty("entriesUsed").GetInt32());
        Assert.True((await home.GetFromJsonAsync<JsonElement>("/api/traveller/trips/options", ct)).EnumerateArray().Single(o => o.GetProperty("draftId").GetGuid() == draftId).GetProperty("entryRightReady").GetBoolean());
        var trip = await home.PostAsJsonAsync("/api/traveller/trips", Trip(), ct);
        Assert.True(trip.IsSuccessStatusCode, await trip.Content.ReadAsStringAsync(ct));

        // One entry at JM's border uses the single entry.
        var entry = await (await sim.PostAsJsonAsync("/border/v1/JM/crossings", new { documentNumber = passport, issuingCountry = "JOR", direction = "Entry", at = DateTimeOffset.UtcNow, eventId = $"er-{Guid.NewGuid():N}"[..16], timeZone = "America/Jamaica" }, ct))
            .EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.Equal(1, entry.GetProperty("linked").GetInt32());
        var used = await WaitForRightAsync(home, "used-up", ct);
        Assert.Equal(1, used.GetProperty("entriesUsed").GetInt32());
        Assert.False((await home.GetFromJsonAsync<JsonElement>("/api/traveller/trips/options", ct)).EnumerateArray().Single(o => o.GetProperty("draftId").GetGuid() == draftId).GetProperty("entryRightReady").GetBoolean());
    }

    private static Task<JsonElement> WaitForRightAsync(HttpClient home, string status, CancellationToken ct) =>
        PilotStack.WaitForAsync(
            async () => (await home.GetFromJsonAsync<JsonElement>("/api/traveller/entry-rights", ct)).EnumerateArray().FirstOrDefault(),
            r => r.ValueKind == JsonValueKind.Object && r.GetProperty("status").GetString() == status,
            $"entry right {status}");

    private static async Task GrantAsync(PilotStack stack, HttpClient home, CancellationToken ct)
    {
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
    }
}
