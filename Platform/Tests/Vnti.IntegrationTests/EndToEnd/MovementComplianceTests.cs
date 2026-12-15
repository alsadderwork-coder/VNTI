using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// Movement compliance (FR-MOV): signed border feeds are ingested idempotently, corrections and
/// out-of-order events are reconciled, discrepancies wait for an officer, and another country can
/// receive only a released summary, never raw crossings.
/// </summary>
public sealed class MovementComplianceTests(PostgresFixture postgres)
{
    private static readonly string[] MovementScope = ["movement-compliance"];

    [Fact]
    public async Task Border_feeds_are_reconciled_and_reviewed_by_officers()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var hub = stack.Client("hub");
        var sim = stack.Client("simulators");
        await PilotStack.WaitForAsync(() => hub.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");
        PilotStack.UseToken(hub, await TravellerFlow.RegisterAndSignInAsync(hub, sim, $"mov-{Guid.NewGuid():N}@example.test", ct));
        var passport = $"MV{Random.Shared.Next(1000000, 9999999)}";
        await TravellerFlow.ActivateProfileAsync(hub, "Omar", $"Travel{Guid.NewGuid():N}"[..12], passport, ct);
        await TravellerFlow.ApplyAndPayAsync(hub, sim, ["SA", "AE"], ct);
        await TravellerFlow.WaitForStatusAsync(hub, "AE", "Granted", ct);
        var now = DateTimeOffset.UtcNow;
        var run = Guid.NewGuid().ToString("N")[..8];

        async Task<JsonElement> Cross(object body) =>
            await (await sim.PostAsJsonAsync("/border/v1/AE/crossings", body, ct)).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>(ct);

        // A 41-day stay against a 30-day authorisation.
        var first = await Cross(new { documentNumber = passport, issuingCountry = "JOR", direction = "Entry", at = now.AddDays(-45), eventId = $"e1-{run}", timeZone = "Asia/Dubai" });
        Assert.Equal(1, first.GetProperty("linked").GetInt32());
        await Cross(new { documentNumber = passport, issuingCountry = "JOR", direction = "Exit", at = now.AddDays(-5), eventId = $"x1-{run}", timeZone = "Asia/Dubai" });
        var duplicate = await Cross(new { documentNumber = passport, issuingCountry = "JOR", direction = "Entry", at = now.AddDays(-45), eventId = $"e1-{run}", timeZone = "Asia/Dubai" });
        Assert.Equal(1, duplicate.GetProperty("duplicates").GetInt32());

        var aeSupervisor = await TravellerFlow.SignedInAsync(stack, "AE", "supervisor@ae.vnti.test");
        var open = await aeSupervisor.GetFromJsonAsync<JsonElement>("/api/countries/AE/movement/discrepancies?status=Open", ct);
        var overstay = open.EnumerateArray().Single();
        Assert.Equal("OverstayCandidate", overstay.GetProperty("kind").GetString());
        var number = overstay.GetProperty("authorisationNumber").GetString()!;

        // The border system corrects the exit time; the candidate is resolved by the new data.
        await Cross(new { documentNumber = passport, issuingCountry = "JOR", direction = "Exit", at = now.AddDays(-30), eventId = $"x1c-{run}", correctsEventId = $"x1-{run}", timeZone = "Asia/Dubai" });
        var dismissed = await aeSupervisor.GetFromJsonAsync<JsonElement>("/api/countries/AE/movement/discrepancies?status=Dismissed", ct);
        // Both the early "no exit yet" candidate and the overstay candidate were resolved by later data.
        Assert.Equal(2, dismissed.GetArrayLength());
        Assert.All(dismissed.EnumerateArray(), d => Assert.Equal("reconciliation", d.GetProperty("reviewedBy").GetString()));

        // A delayed, older entry arrives out of order: two entries in a row mean a missing exit.
        await Cross(new { documentNumber = passport, issuingCountry = "JOR", direction = "Entry", at = now.AddDays(-120), eventId = $"e0-{run}", timeZone = "Asia/Dubai" });
        var missingExit = (await aeSupervisor.GetFromJsonAsync<JsonElement>("/api/countries/AE/movement/discrepancies?status=Open", ct)).EnumerateArray().Single();
        Assert.Equal("ExitNotRecorded", missingExit.GetProperty("kind").GetString());
        var id = missingExit.GetProperty("id").GetGuid();

        // Only an officer establishes a violation, and only with a recorded basis.
        Assert.Equal(HttpStatusCode.BadRequest, (await aeSupervisor.PostAsJsonAsync($"/api/countries/AE/movement/discrepancies/{id}/review", new { establish = true, note = " " }, ct)).StatusCode);
        var reviewed = await (await aeSupervisor.PostAsJsonAsync($"/api/countries/AE/movement/discrepancies/{id}/review", new { establish = false, note = "Exit confirmed by the land border paper log (synthetic)." }, ct)).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.Equal("Dismissed", reviewed.GetProperty("status").GetString());

        // Unsigned feeds are rejected.
        var unsigned = await stack.Client("AE").PostAsJsonAsync("/movement/v1/border-events", new { items = Array.Empty<object>() }, ct);
        Assert.Equal(HttpStatusCode.Unauthorized, unsigned.StatusCode);

        var history = await aeSupervisor.GetFromJsonAsync<JsonElement>($"/api/countries/AE/movement/authorisations/{number}", ct);
        Assert.Equal(4, history.GetProperty("borderEvents").GetArrayLength());
        Assert.Contains(history.GetProperty("borderEvents").EnumerateArray(), e => e.GetProperty("state").GetString() == "Corrected");
        Assert.DoesNotContain(passport, history.GetRawText(), StringComparison.Ordinal);

        // SA asks AE for movement compliance and receives a summary, not crossings.
        var saOfficer = await TravellerFlow.SignedInAsync(stack, "SA", "officer@sa.vnti.test");
        var saCase = (await PilotStack.WaitForAsync(() => saOfficer.GetFromJsonAsync<JsonElement>("/api/countries/SA/applications?status=UnderReview", ct), q => q.GetArrayLength() == 1, "SA queue"))[0].GetProperty("id").GetGuid();
        (await saOfficer.PostAsJsonAsync($"/api/countries/SA/applications/{saCase}/cross-border-requests", new
        {
            sourceCountry = "AE",
            purpose = "Check compliance with earlier AE stays for this application",
            legalBasis = "SA-AE data exchange arrangement, article 6 (synthetic)",
            scope = MovementScope,
        }, ct)).EnsureSuccessStatusCode();
        var incoming = await PilotStack.WaitForAsync(() => aeSupervisor.GetFromJsonAsync<JsonElement>("/api/countries/AE/cross-border-requests/incoming", ct), r => r.GetArrayLength() == 1, "AE incoming request");
        (await aeSupervisor.PostAsJsonAsync($"/api/countries/AE/cross-border-requests/{incoming[0].GetProperty("id").GetGuid()}/decide", new { release = true, scope = MovementScope, note = "Summary only." }, ct)).EnsureSuccessStatusCode();
        var answered = await PilotStack.WaitForAsync(
            () => saOfficer.GetFromJsonAsync<JsonElement>($"/api/countries/SA/applications/{saCase}/cross-border-requests", ct),
            r => r.GetArrayLength() == 1 && r[0].GetProperty("status").GetString() != "Pending",
            "SA answer");
        var movement = answered[0].GetProperty("data").GetProperty("movement");
        Assert.Equal("AE", movement.GetProperty("jurisdiction").GetString());
        Assert.Equal(0, movement.GetProperty("establishedViolations").GetInt32());
        Assert.False(movement.TryGetProperty("borderEvents", out _));
    }
}
