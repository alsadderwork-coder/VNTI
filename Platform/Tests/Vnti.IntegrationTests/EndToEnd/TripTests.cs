using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// ADR-041, ADR-063 (walkthrough item 14): the traveller asks for trip clearance under a granted pre-clearance, within the
/// destination's window before departure, with the purpose from the destination's list, the stay and a new selfie the home
/// country re-checks. The destination checks its own record, reopens the run at the trip entry, consults the issuer (the
/// traveller's home service), re-screens and re-assesses, and answers clear or action needed. A second trip queues behind
/// the first. With auto-clear off, a clean trip waits for an officer. Synthetic data only.
/// </summary>
public sealed class TripTests(PostgresFixture postgres)
{
    private static object Trip(Guid draftId, string mode, DateTimeOffset departure, string purpose = "business", int stay = 7, string? face = null, string? carrier = null, string? service = null, string? booking = null, bool confirmed = true) => new
    {
        draftId,
        mode,
        carrier,
        serviceNumber = service,
        arrivalDate = DateOnly.FromDateTime(departure.UtcDateTime),
        bookingReference = booking,
        departureDate = DateOnly.FromDateTime(departure.UtcDateTime),
        purpose,
        stayDays = stay,
        faceToken = face ?? $"face-{Guid.NewGuid():N}",
        passportConfirmed = confirmed,
    };

    [Fact]
    public async Task A_trip_clearance_runs_the_trip_path_consults_the_issuer_and_is_answered()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var home = stack.Client("home");
        var sim = stack.Client("simulators");
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");

        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, sim, $"trip-{Guid.NewGuid():N}@example.test", ct));
        await TravellerFlow.ActivateProfileAsync(home, "Leah", $"Trip{Guid.NewGuid():N}"[..12], $"TR{Random.Shared.Next(1000000, 9999999)}", ct, nationality: "GBR"); // ADR-074: JM sells entry rights to JOR, not GBR
        await TravellerFlow.ApplyAndPayAsync(home, sim, ["JM"], ct);
        var draftId = (await home.GetFromJsonAsync<JsonElement>("/api/traveller/applications", ct)).EnumerateArray().Single(a => a.GetProperty("destination").GetString() == "JM").GetProperty("id").GetGuid();
        var soon = DateTimeOffset.UtcNow.AddHours(3);

        // Only under a granted authorisation.
        var early = await home.PostAsJsonAsync("/api/traveller/trips", Trip(draftId, "air", soon, carrier: "BW", service: "BW414", booking: "XYZ123"), ct);
        Assert.Equal(HttpStatusCode.Conflict, early.StatusCode);

        var (officer, caseId) = await GrantAsync(stack, home, ct);

        // The form offers JM's window, longest stay and purposes.
        var options = await home.GetFromJsonAsync<JsonElement>("/api/traveller/trips/options", ct);
        var option = options.EnumerateArray().Single(o => o.GetProperty("draftId").GetGuid() == draftId);
        Assert.Equal(168, option.GetProperty("windowHours").GetInt32());
        Assert.Equal(90, option.GetProperty("maxStayDays").GetInt32());
        Assert.Contains(option.GetProperty("purposes").EnumerateArray(), p => p.GetProperty("code").GetString() == "business");

        // Bad input is refused, and a failed selfie sends nothing.
        async Task Refused(object body, string field)
        {
            var response = await home.PostAsJsonAsync("/api/traveller/trips", body, ct);
            var text = await response.Content.ReadAsStringAsync(ct);
            Assert.True(response.StatusCode == HttpStatusCode.BadRequest && text.Contains(field, StringComparison.Ordinal), text);
        }

        await Refused(Trip(draftId, "rocket", soon), "mode");
        await Refused(Trip(draftId, "air", DateTimeOffset.UtcNow.AddDays(9)), "departureDate");
        await Refused(Trip(draftId, "air", DateTimeOffset.UtcNow.AddDays(-2)), "departureDate");
        await Refused(Trip(draftId, "air", soon, purpose: "holiday"), "purpose");
        await Refused(Trip(draftId, "air", soon, stay: 0), "stayDays");
        await Refused(Trip(draftId, "air", soon, face: "selfie-nomatch"), "faceToken");
        await Refused(Trip(draftId, "air", soon, confirmed: false), "passportConfirmed"); // ADR-093: "I will travel with this passport"
        Assert.False(option.GetProperty("passport").GetProperty("replaced").GetBoolean());
        Assert.StartsWith("TR", option.GetProperty("passport").GetProperty("number").GetString(), StringComparison.Ordinal);
        Assert.Equal(0, (await home.GetFromJsonAsync<JsonElement>("/api/traveller/trips", ct)).GetArrayLength());

        // Two trips: the second queues behind the first; both are answered. A third, longer than JM allows, waits for an officer (ADR-093).
        var first = await home.PostAsJsonAsync("/api/traveller/trips", Trip(draftId, "air", soon, carrier: "BW", service: "BW414", booking: "XYZ123"), ct);
        Assert.True(first.IsSuccessStatusCode, await first.Content.ReadAsStringAsync(ct));
        var declared = await first.Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.Equal("checking", declared.GetProperty("status").GetString());
        Assert.True(declared.GetProperty("identityRechecked").GetBoolean());
        (await home.PostAsJsonAsync("/api/traveller/trips", Trip(draftId, "sea", DateTimeOffset.UtcNow.AddHours(20), purpose: "tourism", stay: 10, carrier: "Island ferry"), ct)).EnsureSuccessStatusCode();
        (await home.PostAsJsonAsync("/api/traveller/trips", Trip(draftId, "air", DateTimeOffset.UtcNow.AddHours(22), stay: 120), ct)).EnsureSuccessStatusCode();

        var trips = await PilotStack.WaitForAsync(
            () => home.GetFromJsonAsync<JsonElement>("/api/traveller/trips", ct),
            t => t.GetArrayLength() == 3 && t.EnumerateArray().Count(x => x.GetProperty("status").GetString() == "clear") == 2,
            "both trips without a finding cleared");
        foreach (var trip in trips.EnumerateArray())
        {
            if (trip.GetProperty("stayDays").GetInt32() == 120)
            {
                Assert.Equal("checking", trip.GetProperty("status").GetString());
            }
            else
            {
                Assert.True(trip.GetProperty("status").GetString() == "clear", trip.ToString());
                Assert.Equal(0, trip.GetProperty("reasons").GetArrayLength());
            }
        }

        // The officer opens the trip's own page, which claims it, and confirms the finding with a reason; the traveller is asked to act.
        var held = await PilotStack.WaitForAsync(() => officer.GetFromJsonAsync<JsonElement>("/api/countries/JM/trip-clearances?status=NeedsOfficer", ct), l => l.GetArrayLength() == 1, "the long stay waits for an officer");
        var longStay = held[0].GetProperty("id").GetGuid();
        (await officer.PostAsync($"/api/countries/JM/applications/{caseId}/open", null, ct)).EnsureSuccessStatusCode();
        var tripPage = await officer.GetFromJsonAsync<JsonElement>($"/api/countries/JM/trip-clearances/{longStay}", ct);
        Assert.Equal("mine", tripPage.GetProperty("claim").GetProperty("state").GetString());
        Assert.StartsWith("TR", tripPage.GetProperty("traveller").GetProperty("passportNumber").GetString(), StringComparison.Ordinal);
        Assert.Contains("stay-too-long", tripPage.GetProperty("recordProblems").EnumerateArray().Select(r => r.GetString()));
        Assert.Equal(HttpStatusCode.BadRequest, (await officer.PostAsJsonAsync($"/api/countries/JM/applications/{caseId}/trips/{longStay}/decision", new { clear = false }, ct)).StatusCode);
        (await officer.PostAsJsonAsync($"/api/countries/JM/applications/{caseId}/trips/{longStay}/decision", new { clear = false, note = "Longer than the approval allows." }, ct)).EnsureSuccessStatusCode();
        trips = await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/api/traveller/trips", ct), t => t.EnumerateArray().All(x => x.GetProperty("status").GetString() != "checking"), "every trip answered");
        var refusedTrip = trips.EnumerateArray().Single(t => t.GetProperty("stayDays").GetInt32() == 120);
        Assert.Equal("actionNeeded", refusedTrip.GetProperty("status").GetString());
        Assert.Contains("stay-too-long", refusedTrip.GetProperty("reasons").EnumerateArray().Select(r => r.GetString()));
        Assert.DoesNotContain("Longer than", refusedTrip.ToString(), StringComparison.Ordinal);

        // The destination sees the checks with what was declared, the issuer's answer and a fresh assessment round; the booking reference never reached it.
        var checks = await officer.GetFromJsonAsync<JsonElement>($"/api/countries/JM/applications/{caseId}/trips", ct);
        Assert.Equal(3, checks.GetArrayLength());
        Assert.Equal(2, checks.EnumerateArray().Count(c => c.GetProperty("status").GetString() == "Clear"));
        Assert.All(checks.EnumerateArray(), c => Assert.True(c.GetProperty("identityRechecked").GetBoolean()));
        Assert.Contains(checks.EnumerateArray(), c => c.GetProperty("purpose").GetString() == "tourism" && c.GetProperty("stayDays").GetInt32() == 10);
        Assert.DoesNotContain("XYZ123", checks.ToString(), StringComparison.Ordinal);
        var detail = await officer.GetFromJsonAsync<JsonElement>($"/api/countries/JM/applications/{caseId}", ct);
        Assert.Equal(3, detail.GetProperty("checks").EnumerateArray().Count(c => c.GetProperty("checkKind").GetString() == "consultIssuer" && c.GetProperty("resultCode").GetString() == "passed"));

        // OP item 16: "Coming to us" lists JM's trip clearances with their status; "Our travellers" at the hosting home lists
        // the same requests by destination and status, never the destination's reasons.
        var arriving = await officer.GetFromJsonAsync<JsonElement>("/api/countries/JM/trip-clearances", ct);
        Assert.Equal(3, arriving.GetArrayLength());
        Assert.Equal(2, arriving.EnumerateArray().Count(t => t.GetProperty("status").GetString() == "Clear"));
        Assert.Equal(1, (await officer.GetFromJsonAsync<JsonElement>("/api/countries/JM/trip-clearances?status=ActionNeeded", ct)).GetArrayLength());
        Assert.Equal(HttpStatusCode.BadRequest, (await officer.GetAsync("/api/countries/JM/trip-clearances?status=Lost", ct)).StatusCode);
        var reviewer = stack.Client("home");
        PilotStack.UseToken(reviewer, await PilotStack.SignInAsync(reviewer, "/auth/v1/platform/login", "reviewer@platform.vnti.test", PilotStack.Password));
        var ours = await reviewer.GetFromJsonAsync<JsonElement>("/api/platform/trips?destination=JM", ct);
        Assert.Equal(3, ours.GetArrayLength());
        Assert.All(ours.EnumerateArray(), t => Assert.False(t.TryGetProperty("reasons", out _)));
        Assert.Equal(HttpStatusCode.Forbidden, (await home.GetAsync("/api/platform/trips", ct)).StatusCode);

        // ADR-076: officers on both sides see the person. The case has the passport photo and the live photo of the identity
        // check, each trip its own selfie; none of them is listed among the documents the traveller sent.
        var photos = detail.GetProperty("photos").EnumerateArray().ToList();
        Assert.Equal(["live", "passport", "trip", "trip", "trip"], photos.Select(p => p.GetProperty("kind").GetString()!).Order(StringComparer.Ordinal).ToArray());
        Assert.Equal(checks.EnumerateArray().Select(c => c.GetProperty("id").GetGuid()).Order().ToArray(), photos.Where(p => p.GetProperty("kind").GetString() == "trip").Select(p => p.GetProperty("tripCheckId").GetGuid()).Order().ToArray());
        Assert.DoesNotContain(detail.GetProperty("attachments").EnumerateArray(), a => a.GetProperty("fileName").GetString()!.Contains("photo", StringComparison.Ordinal));
        foreach (var photo in photos)
        {
            var picture = await officer.GetAsync($"/api/countries/JM/applications/{caseId}/attachments/{photo.GetProperty("id").GetGuid()}", ct);
            Assert.Equal("image/png", picture.Content.Headers.ContentType?.MediaType);
        }

        Assert.All(arriving.EnumerateArray(), t => Assert.Equal(JsonValueKind.String, t.GetProperty("photoId").ValueKind));
        Assert.All(ours.EnumerateArray(), t => Assert.True(t.GetProperty("hasPhoto").GetBoolean()));
        Assert.Equal("image/png", (await reviewer.GetAsync($"/api/platform/trips/{ours[0].GetProperty("id").GetGuid()}/photo", ct)).Content.Headers.ContentType?.MediaType);
        Assert.Equal(HttpStatusCode.Forbidden, (await home.GetAsync($"/api/platform/trips/{ours[0].GetProperty("id").GetGuid()}/photo", ct)).StatusCode);
        Assert.Equal("image/png", (await home.GetAsync("/api/traveller/profile/photos/live", ct)).Content.Headers.ContentType?.MediaType);

        // Only a trip held for an officer can be decided.
        var answered = checks[0].GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Conflict, (await officer.PostAsJsonAsync($"/api/countries/JM/applications/{caseId}/trips/{answered}/decision", new { clear = true }, ct)).StatusCode);

        // ADR-098: a cancelled trip stays in the traveller's list, and the destination is told.
        var removed = trips[0].GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.NoContent, (await home.DeleteAsync($"/api/traveller/trips/{removed}", ct)).StatusCode);
        var kept = await home.GetFromJsonAsync<JsonElement>("/api/traveller/trips", ct);
        Assert.Equal(3, kept.GetArrayLength());
        Assert.Equal(removed, kept.EnumerateArray().Single(t => t.GetProperty("status").GetString() == "cancelled").GetProperty("id").GetGuid());
        await PilotStack.WaitForAsync(() => officer.GetFromJsonAsync<JsonElement>($"/api/countries/JM/applications/{caseId}/trips", ct),
            c => c.EnumerateArray().Count(t => t.GetProperty("status").GetString() == "Cancelled") == 1, "the destination knows of the cancelled trip");
    }

    [Fact]
    public async Task With_auto_clear_off_a_clean_trip_waits_for_an_officer()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var home = stack.Client("home");
        var sim = stack.Client("simulators");
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");

        // JM publishes a version of its pre-clearance whose workflow does not clear trips automatically (two supervisors).
        var seed = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Data", "Seeds"), "JM-*.CountryPack.json").Single();
        var pack = JsonNode.Parse(await File.ReadAllTextAsync(seed, ct))!;
        var definition = pack["definition"]!;
        definition["workflow"]!["tripAutoClear"] = false;
        var jm = await TravellerFlow.SignedInAsync(stack, "JM", "supervisor@jm.vnti.test");
        var created = await jm.PostAsJsonAsync("/api/countries/JM/products", new { productCode = "JM-PRECLEARANCE", name = pack["name"]!.GetValue<string>(), definition }, ct);
        Assert.True(created.IsSuccessStatusCode, await created.Content.ReadAsStringAsync(ct));
        var versionId = (await created.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("id").GetGuid();
        (await jm.PostAsJsonAsync($"/api/countries/JM/products/{versionId}/publish", new { changeNote = "Integration test: officer clears trips" }, ct)).EnsureSuccessStatusCode();
        var second = await TravellerFlow.SignedInAsync(stack, "JM", "supervisor2@jm.vnti.test");
        (await second.PostAsync($"/api/countries/JM/products/{versionId}/approve", null, ct)).EnsureSuccessStatusCode();
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct),
            c => c.EnumerateArray().Any(p => p.GetProperty("productCode").GetString() == "JM-PRECLEARANCE" && p.GetProperty("version").GetInt32() == 2), "JM version 2 at the home");

        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, sim, $"hold-{Guid.NewGuid():N}@example.test", ct));
        await TravellerFlow.ActivateProfileAsync(home, "Noor", $"Hold{Guid.NewGuid():N}"[..12], $"HD{Random.Shared.Next(1000000, 9999999)}", ct, nationality: "GBR");
        await TravellerFlow.ApplyAndPayAsync(home, sim, ["JM"], ct);
        var draftId = (await home.GetFromJsonAsync<JsonElement>("/api/traveller/applications", ct)).EnumerateArray().Single(a => a.GetProperty("destination").GetString() == "JM").GetProperty("id").GetGuid();
        var (officer, caseId) = await GrantAsync(stack, home, ct);

        (await home.PostAsJsonAsync("/api/traveller/trips", Trip(draftId, "air", DateTimeOffset.UtcNow.AddHours(4)), ct)).EnsureSuccessStatusCode();
        (await home.PostAsJsonAsync("/api/traveller/trips", Trip(draftId, "air", DateTimeOffset.UtcNow.AddHours(10), purpose: "family"), ct)).EnsureSuccessStatusCode();
        var held = await PilotStack.WaitForAsync(
            () => officer.GetFromJsonAsync<JsonElement>($"/api/countries/JM/applications/{caseId}/trips", ct),
            c => c.GetArrayLength() == 2 && c.EnumerateArray().All(x => x.GetProperty("status").GetString() == "AwaitingOfficer"),
            "both trips held for an officer");
        Assert.All((await home.GetFromJsonAsync<JsonElement>("/api/traveller/trips", ct)).EnumerateArray(), t => Assert.Equal("checking", t.GetProperty("status").GetString()));

        var cleared = held.EnumerateArray().Single(c => c.GetProperty("purpose").GetString() == "business").GetProperty("id").GetGuid();
        var refused = held.EnumerateArray().Single(c => c.GetProperty("purpose").GetString() == "family").GetProperty("id").GetGuid();
        // ADR-085: no action on a case nobody claimed, whatever the role.
        var unclaimed = await officer.PostAsJsonAsync($"/api/countries/JM/applications/{caseId}/trips/{cleared}/decision", new { clear = true }, ct);
        Assert.Contains("claim-first", await unclaimed.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
        (await officer.PostAsync($"/api/countries/JM/applications/{caseId}/claim", null, ct)).EnsureSuccessStatusCode();
        (await officer.PostAsJsonAsync($"/api/countries/JM/applications/{caseId}/trips/{cleared}/decision", new { clear = true }, ct)).EnsureSuccessStatusCode();
        var decided = await officer.PostAsJsonAsync($"/api/countries/JM/applications/{caseId}/trips/{refused}/decision", new { clear = false, note = "Ask again with the host's address." }, ct);
        Assert.True(decided.IsSuccessStatusCode, await decided.Content.ReadAsStringAsync(ct));
        var after = await officer.GetFromJsonAsync<JsonElement>($"/api/countries/JM/applications/{caseId}", ct);
        Assert.Equal(JsonValueKind.Null, after.GetProperty("summary").GetProperty("openTaskId").ValueKind);
        Assert.False(after.GetProperty("claimable").GetBoolean());
        Assert.False(string.IsNullOrEmpty((await decided.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("decidedBy").GetString()));

        var trips = await PilotStack.WaitForAsync(
            () => home.GetFromJsonAsync<JsonElement>("/api/traveller/trips", ct),
            t => t.EnumerateArray().All(x => x.GetProperty("status").GetString() != "checking"),
            "both trips answered by the officer");
        Assert.Contains(trips.EnumerateArray(), t => t.GetProperty("purpose").GetString() == "business" && t.GetProperty("status").GetString() == "clear");
        Assert.Contains(trips.EnumerateArray(), t => t.GetProperty("purpose").GetString() == "family" && t.GetProperty("status").GetString() == "actionNeeded"
            && t.GetProperty("reasons").EnumerateArray().Single().GetString() == "officer-action-needed");

        // Asking the traveller to act never revokes the pre-clearance.
        await TravellerFlow.WaitForStatusAsync(home, "JM", "Granted", ct);

        // ADR-098: a trip that waits for an officer is in the menu's number, and leaves it when the traveller cancels.
        async Task<int> WaitingTripsAsync() => (await officer.GetFromJsonAsync<JsonElement>("/api/countries/JM/applications/waiting", ct)).GetProperty("trips").GetProperty("count").GetInt32();
        Assert.Equal(0, await WaitingTripsAsync());
        var third = await (await home.PostAsJsonAsync("/api/traveller/trips", Trip(draftId, "air", DateTimeOffset.UtcNow.AddHours(12), purpose: "tourism"), ct)).Content.ReadFromJsonAsync<JsonElement>(ct);
        await PilotStack.WaitForAsync(WaitingTripsAsync, n => n == 1, "the third trip waits for an officer");
        (await home.DeleteAsync($"/api/traveller/trips/{third.GetProperty("id").GetGuid()}", ct)).EnsureSuccessStatusCode();
        await PilotStack.WaitForAsync(WaitingTripsAsync, n => n == 0, "the cancelled trip waits for nobody");
    }

    internal static async Task<(HttpClient Officer, Guid CaseId)> GrantAsync(PilotStack stack, HttpClient home, CancellationToken ct)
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
        return (officer, caseId);
    }
}
