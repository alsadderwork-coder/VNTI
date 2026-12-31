using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Vnti.Api.Common;
using Vnti.Api.Common.Federation;
using Vnti.Infra.NHibernate;
using Vnti.Infra.Services.Trips;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// ADR-074: the traveller pays one application fee to the country that hosts the profile; at trip time a nationality
/// that needs a visa buys an entry right, which the destination issues through its own eVisa system (simulated). ADR-087:
/// the trip's identity check comes first, then the trip waits for the right and goes for clearance once it is issued; each border entry uses one entry. Synthetic data only: JM's entry types for
/// JOR nationals are demo values, not Jamaica's visa policy.
/// </summary>
public sealed class EntryRightTests(PostgresFixture postgres)
{
    [Fact]
    public async Task A_trip_checks_identity_first_waits_for_its_entry_right_and_an_entry_uses_it()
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

        // Get clearance offers JM's entry types to a JOR national, and a trip without one chosen is refused.
        async Task<JsonElement> OptionAsync() => (await home.GetFromJsonAsync<JsonElement>("/api/traveller/trips/options", ct)).EnumerateArray().Single(o => o.GetProperty("draftId").GetGuid() == draftId);
        var option = await OptionAsync();
        Assert.False(option.GetProperty("entryRightReady").GetBoolean());
        Assert.Equal(["tourist-30", "business-multi"], option.GetProperty("entryTypes").EnumerateArray().Select(e => e.GetProperty("code").GetString()).ToArray());
        var departure = DateTimeOffset.UtcNow.AddHours(3);
        Task<HttpResponseMessage> AddAsync(string? entryType, string? face = null) => home.PostAsJsonAsync("/api/traveller/trips",
            new { draftId, mode = "air", arrivalDate = DateOnly.FromDateTime(departure.UtcDateTime), departureDate = DateOnly.FromDateTime(departure.UtcDateTime), purpose = "business", stayDays = 7, faceToken = face ?? $"face-{Guid.NewGuid():N}", entryType, passportConfirmed = true }, ct);
        async Task<JsonElement> AddedAsync(string? entryType)
        {
            var response = await AddAsync(entryType);
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(ct));
            return await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        }

        async Task<JsonElement[]> RightsAsync() => [.. (await home.GetFromJsonAsync<JsonElement>("/api/traveller/entry-rights", ct)).EnumerateArray()];
        async Task<JsonElement> TripAsync(Guid id) => (await home.GetFromJsonAsync<JsonElement>("/api/traveller/trips", ct)).EnumerateArray().Single(t => t.GetProperty("id").GetGuid() == id);
        var refused = await AddAsync(null);
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Contains("entry-right-required", await refused.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.BadRequest, (await AddAsync("diplomatic")).StatusCode);

        // ADR-087: the identity check comes before the payment. A failed one asks for no entry right.
        Assert.Equal(HttpStatusCode.BadRequest, (await AddAsync("tourist-30", "selfie-nomatch")).StatusCode);
        Assert.Empty(await RightsAsync());

        // Passed: the trip waits, JM answers with its own checkout, and a second trip cannot wait next to it.
        var trip = await AddedAsync("tourist-30");
        Assert.Equal("waitingEntryRight", trip.GetProperty("status").GetString());
        Assert.True(trip.GetProperty("identityRechecked").GetBoolean());
        var second = await AddAsync("tourist-30");
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Contains("trip-waiting", await second.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
        var due = await WaitForRightAsync(home, "payment-required", ct);
        Assert.Equal(15500m, due.GetProperty("quote").GetProperty("total").GetDecimal());
        Assert.Equal("JMD", due.GetProperty("quote").GetProperty("currency").GetString());

        // A departure that passes before the right is paid ends the trip and says why.
        await ExecuteAsync(stack.VaultDatabase, "UPDATE traveller_trip SET departure_at = now() - interval '1 minute' WHERE status = 'WaitingEntryRight'", ct);
        await stack.Home.Services.GetRequiredService<HomeJobsWorker>().RunOnceAsync(ct);
        var late = await TripAsync(trip.GetProperty("id").GetGuid());
        Assert.Equal("actionNeeded", late.GetProperty("status").GetString());
        Assert.Equal("entry-right-late", late.GetProperty("reasons")[0].GetString());

        // A trip removed while it waits leaves the request open; the next trip of the same type joins it instead of paying twice.
        trip = await AddedAsync("tourist-30");
        Assert.Equal(due.GetProperty("id").GetGuid(), trip.GetProperty("entryRight").GetProperty("id").GetGuid());
        (await home.DeleteAsync($"/api/traveller/trips/{trip.GetProperty("id").GetGuid()}", ct)).EnsureSuccessStatusCode();
        trip = await AddedAsync("tourist-30");
        Assert.Equal(due.GetProperty("id").GetGuid(), trip.GetProperty("entryRight").GetProperty("id").GetGuid());
        Assert.Single(await RightsAsync());

        // Paid: JM's eVisa system issues it, and the waiting trip goes for clearance by itself.
        var checkoutId = due.GetProperty("checkoutUrl").GetString()!.Split('/').Last();
        (await sim.PostAsync($"/payments/v1/checkouts/{checkoutId}/complete?outcome=paid", null, ct)).EnsureSuccessStatusCode();
        var issued = await WaitForRightAsync(home, "issued", ct);
        Assert.StartsWith("JM-EV-", issued.GetProperty("number").GetString(), StringComparison.Ordinal);
        Assert.False(string.IsNullOrEmpty(issued.GetProperty("evisaReference").GetString()));
        Assert.Equal(1, issued.GetProperty("entriesAllowed").GetInt32());
        Assert.Equal(0, issued.GetProperty("entriesUsed").GetInt32());
        Assert.True((await OptionAsync()).GetProperty("entryRightReady").GetBoolean());
        var sent = trip.GetProperty("id").GetGuid();
        await PilotStack.WaitForAsync(() => TripAsync(sent), t => t.GetProperty("status").GetString() is "clear" or "actionNeeded", "JM's answer to the trip that waited");
        Assert.NotEqual(JsonValueKind.Null, (await TripAsync(sent)).GetProperty("checkedAt").ValueKind);

        // With a usable right the next trip needs no type and no payment, only its own check.
        Assert.Equal("checking", (await AddedAsync(null)).GetProperty("status").GetString());
        Assert.Single(await RightsAsync());

        // One entry at JM's border uses the single entry.
        var entry = await (await sim.PostAsJsonAsync("/border/v1/JM/crossings", new { documentNumber = passport, issuingCountry = "JOR", direction = "Entry", at = DateTimeOffset.UtcNow, eventId = $"er-{Guid.NewGuid():N}"[..16], timeZone = "America/Jamaica" }, ct))
            .EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.Equal(1, entry.GetProperty("linked").GetInt32());
        var used = await WaitForRightAsync(home, "used-up", ct);
        Assert.Equal(1, used.GetProperty("entriesUsed").GetInt32());
        Assert.False((await OptionAsync()).GetProperty("entryRightReady").GetBoolean());

        // JM does not issue the next one: the trip that waits for it ends with that reason and is never sent.
        trip = await AddedAsync("business-multi");
        var rightId = trip.GetProperty("entryRight").GetProperty("id").GetGuid();
        await PilotStack.WaitForAsync(RightsAsync, r => r.Any(x => x.GetProperty("id").GetGuid() == rightId && x.GetProperty("status").GetString() == "payment-required"), "second entry right to pay");
        using (var scope = stack.Home.Services.CreateScope())
        {
            await ExecuteAsync(stack.VaultDatabase, $"UPDATE traveller_entry_right SET status = 'refused' WHERE id = '{rightId}'", ct);
            await scope.ServiceProvider.GetRequiredService<SvcTrips>().FollowEntryRightAsync(rightId, ct);
            await scope.ServiceProvider.GetRequiredKeyedService<UnitOfWork>(MessageDispatcher.VaultStoreKey).CommitAsync(ct);
        }

        var ended = await TripAsync(trip.GetProperty("id").GetGuid());
        Assert.Equal("actionNeeded", ended.GetProperty("status").GetString());
        Assert.Equal("entry-right-refused", ended.GetProperty("reasons")[0].GetString());
    }

    private static async Task ExecuteAsync(string database, string sql, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(database);
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand(sql, connection);
        Assert.Equal(1, await command.ExecuteNonQueryAsync(ct));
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
