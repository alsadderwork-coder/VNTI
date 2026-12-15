using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// FR-CRE-012: each destination sets a carrier check availability target (not below NFR-AVL-001) and a
/// fallback; the hub serves it publicly, so a carrier still gets the fallback when the node does not answer.
/// </summary>
public sealed class CarrierFallbackTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Carrier_gets_the_destination_fallback_when_the_node_does_not_answer()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var hub = stack.Client("hub");
        var sim = stack.Client("simulators");
        await PilotStack.WaitForAsync(() => hub.GetFromJsonAsync<JsonElement>("/carrier-policies", ct), p => p.GetArrayLength() == 2, "carrier policies on the hub");

        var ae = await TravellerFlow.SignedInAsync(stack, "AE", "supervisor@ae.vnti.test");
        var tooLow = await ae.PostAsJsonAsync("/api/countries/AE/carrier-policy", new { availabilityTargetPercent = 99.0m, fallback = "do-not-board", instructions = "x", contact = "" }, ct);
        Assert.Equal(HttpStatusCode.BadRequest, tooLow.StatusCode);
        var noContact = await ae.PostAsJsonAsync("/api/countries/AE/carrier-policy", new { availabilityTargetPercent = 99.9m, fallback = "contact-destination", instructions = "Call us", contact = "" }, ct);
        Assert.Equal(HttpStatusCode.BadRequest, noContact.StatusCode);
        (await ae.PostAsJsonAsync("/api/countries/AE/carrier-policy", new { availabilityTargetPercent = 99.95m, fallback = "do-not-board", instructions = "Synthetic: hold boarding until the AE check answers.", contact = "" }, ct)).EnsureSuccessStatusCode();
        var aePolicy = await PilotStack.WaitForAsync(
            async () => (await hub.GetFromJsonAsync<JsonElement>("/carrier-policies", ct)).EnumerateArray().Single(p => p.GetProperty("destination").GetString() == "AE"),
            p => p.GetProperty("version").GetInt32() == 2,
            "AE policy version 2");
        Assert.Equal("do-not-board", aePolicy.GetProperty("fallback").GetString());

        (await sim.PostAsync("/outages/carrier-link", null, ct)).EnsureSuccessStatusCode();
        var check = await (await sim.PostAsJsonAsync("/verifier/v1/check", new { clientId = "carrier-ae", documentNumber = "ANY1234", issuingCountry = "JOR" }, ct)).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.Equal("unavailable", check.GetProperty("result").GetString());
        Assert.Equal("do-not-board", check.GetProperty("fallback").GetProperty("fallback").GetString());
        Assert.Equal(99.95m, check.GetProperty("fallback").GetProperty("availabilityTargetPercent").GetDecimal());
    }
}
