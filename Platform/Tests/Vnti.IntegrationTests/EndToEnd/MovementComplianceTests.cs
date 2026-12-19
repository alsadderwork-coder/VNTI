using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// OP item 16 (BRD-002): movement compliance was withdrawn from the portal and the API. The signed border feed stays: it
/// is ingested idempotently and links entries to the authorisation (entries used, first-entry confirmation, ADR-061), but
/// no stay counting, discrepancy review, extension or movement summary for other countries remains.
/// </summary>
public sealed class MovementComplianceTests(PostgresFixture postgres)
{
    private static readonly string[] MovementScope = ["movement-compliance"];

    [Fact]
    public async Task Border_feeds_are_still_ingested_but_compliance_review_is_gone()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var home = stack.Client("home-tt"); // ADR-051: a visitor hosted by TT, which decides first
        var sim = stack.Client("simulators");
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");
        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, sim, $"mov-{Guid.NewGuid():N}@example.test", ct));
        var passport = $"MV{Random.Shared.Next(1000000, 9999999)}";
        await TravellerFlow.ActivateProfileAsync(home, "Omar", $"Travel{Guid.NewGuid():N}"[..12], passport, ct);
        await TravellerFlow.ApplyAndPayAsync(home, sim, ["JM", "TT"], ct);
        await TravellerFlow.WaitForStatusAsync(home, "TT", "Granted", ct);
        var now = DateTimeOffset.UtcNow;
        var run = Guid.NewGuid().ToString("N")[..8];

        async Task<JsonElement> Cross(object body) =>
            await (await sim.PostAsJsonAsync("/border/v1/TT/crossings", body, ct)).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>(ct);

        var first = await Cross(new { documentNumber = passport, issuingCountry = "JOR", direction = "Entry", at = now.AddDays(-45), eventId = $"e1-{run}", timeZone = "America/Port_of_Spain" });
        Assert.Equal(1, first.GetProperty("linked").GetInt32());
        var duplicate = await Cross(new { documentNumber = passport, issuingCountry = "JOR", direction = "Entry", at = now.AddDays(-45), eventId = $"e1-{run}", timeZone = "America/Port_of_Spain" });
        Assert.Equal(1, duplicate.GetProperty("duplicates").GetInt32());

        // Unsigned feeds are rejected.
        var unsigned = await stack.IntegrationClient("TT").PostAsJsonAsync("/movement/v1/border-events", new { items = Array.Empty<object>() }, ct);
        Assert.Equal(HttpStatusCode.Unauthorized, unsigned.StatusCode);

        // The compliance endpoints are gone.
        var ttSupervisor = await TravellerFlow.SignedInAsync(stack, "TT", "supervisor@tt.vnti.test");
        Assert.Equal(HttpStatusCode.NotFound, (await ttSupervisor.GetAsync("/api/countries/TT/movement/discrepancies?status=Open", ct)).StatusCode);

        // Another country can no longer ask for a movement summary.
        var jmOfficer = await TravellerFlow.SignedInAsync(stack, "JM", "officer@jm.vnti.test");
        var jmCase = (await PilotStack.WaitForAsync(() => jmOfficer.GetFromJsonAsync<JsonElement>("/api/countries/JM/applications?status=UnderReview", ct), q => q.GetArrayLength() == 1, "JM queue"))[0].GetProperty("applicationNumber").GetString();
        var refused = await jmOfficer.PostAsJsonAsync("/api/countries/JM/cross-border-requests", new
        {
            applicationNumber = jmCase,
            providerCountry = "TT",
            purpose = "Check compliance with earlier TT stays for this application",
            legalBasisCode = "immigration-cooperation",
            scope = MovementScope,
        }, ct);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
    }
}
