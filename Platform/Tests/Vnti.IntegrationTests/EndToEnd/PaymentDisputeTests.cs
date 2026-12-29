using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// Disputes and chargebacks (FR-PAY-006): a lost dispute is recorded on the payment and changes no decision. Fees are not
/// refundable (ADR-084): there is no way to ask for one.
/// </summary>
public sealed class PaymentDisputeTests(PostgresFixture postgres)
{
    [Fact]
    public async Task A_chargeback_is_recorded_on_the_payment()
    {
        await using var stack = await PilotStack.StartAsync(postgres, TravellerFlow.CountryPacks);
        var ct = TestContext.Current.CancellationToken;
        var home = stack.Client("home-tt"); // ADR-051: a visitor applying to TT is hosted by TT
        var sim = stack.Client("simulators");
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");
        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, sim, $"dispute-{Guid.NewGuid():N}@example.test", ct));
        await TravellerFlow.ActivateProfileAsync(home, "Hala", $"Dispute{Guid.NewGuid():N}"[..12], $"DP{Random.Shared.Next(1000000, 9999999)}", ct);
        // ADR-074 as amended: the payment is TT's home approval fee, charged by TT as this visitor's primary country.
        var checkouts = await TravellerFlow.ApplyAndPayAsync(home, sim, ["TT"], ct, payments: 1);
        await TravellerFlow.WaitForStatusAsync(home, "TT", "Granted", ct);

        var tt = await TravellerFlow.SignedInAsync(stack, "TT", "supervisor@tt.vnti.test");
        var applicationId = (await tt.GetFromJsonAsync<JsonElement>("/api/countries/TT/applications", ct))[0].GetProperty("id").GetGuid();
        async Task<JsonElement> PaymentAsync() => (await tt.GetFromJsonAsync<JsonElement>($"/api/countries/TT/applications/{applicationId}", ct)).GetProperty("payment");

        // FR-PAY-014: TT's standard tier targets a decision 72 hours after payment, and this one was decided in time.
        var detail = await tt.GetFromJsonAsync<JsonElement>($"/api/countries/TT/applications/{applicationId}", ct);
        var paidAt = detail.GetProperty("payment").GetProperty("completedAt").GetDateTimeOffset();
        var report = await tt.GetFromJsonAsync<JsonElement>("/api/countries/TT/reports/operations", ct);
        var standard = report.GetProperty("targets").EnumerateArray().Single(r => r.GetProperty("tier").GetString() == "Standard");
        Assert.Equal(1, standard.GetProperty("withinTarget").GetInt32());
        Assert.Equal(0, standard.GetProperty("openOverdue").GetInt32());
        Assert.True(paidAt > DateTimeOffset.UtcNow.AddHours(-1));

        Assert.Equal("Paid", (await PaymentAsync()).GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await tt.PostAsJsonAsync($"/api/countries/TT/applications/{applicationId}/payment/refund", new { amount = 10m, reason = "Not possible" }, ct)).StatusCode);

        (await sim.PostAsync($"/payments/v1/checkouts/{checkouts["TT"]}/dispute?outcome=opened", null, ct)).EnsureSuccessStatusCode();
        await PilotStack.WaitForAsync(PaymentAsync, p => p.GetProperty("status").GetString() == "Disputed", "dispute opened");
        (await sim.PostAsync($"/payments/v1/checkouts/{checkouts["TT"]}/dispute?outcome=lost", null, ct)).EnsureSuccessStatusCode();
        await PilotStack.WaitForAsync(PaymentAsync, p => p.GetProperty("status").GetString() == "ChargedBack", "chargeback");

        // A chargeback does not change the decision on its own.
        await TravellerFlow.WaitForStatusAsync(home, "TT", "Granted", ct);
    }
}
