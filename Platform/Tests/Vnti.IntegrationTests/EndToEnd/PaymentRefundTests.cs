using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// Refunds, disputes and chargebacks (FR-PAY-006): a supervisor refunds part of a paid fee, the provider
/// confirms by signed webhook, a refund beyond what is left is refused, and a lost dispute is recorded.
/// </summary>
public sealed class PaymentRefundTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Partial_refund_then_chargeback_is_recorded_on_the_payment()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var home = stack.Client("home");
        var sim = stack.Client("simulators");
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");
        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, sim, $"refund-{Guid.NewGuid():N}@example.test", ct));
        await TravellerFlow.ActivateProfileAsync(home, "Hala", $"Refund{Guid.NewGuid():N}"[..12], $"RF{Random.Shared.Next(1000000, 9999999)}", ct);
        var checkouts = await TravellerFlow.ApplyAndPayAsync(home, sim, ["TT"], ct);
        await TravellerFlow.WaitForStatusAsync(home, "TT", "Granted", ct);

        var tt = await TravellerFlow.SignedInAsync(stack, "TT", "supervisor@tt.vnti.test");
        var applicationId = (await tt.GetFromJsonAsync<JsonElement>("/api/countries/TT/applications", ct))[0].GetProperty("id").GetGuid();
        async Task<JsonElement> PaymentAsync() => (await tt.GetFromJsonAsync<JsonElement>($"/api/countries/TT/applications/{applicationId}", ct)).GetProperty("payment");
        var amount = (await PaymentAsync()).GetProperty("amount").GetDecimal();

        // FR-PAY-014: TT's standard tier targets a decision 72 hours after payment, and this one was decided in time.
        var detail = await tt.GetFromJsonAsync<JsonElement>($"/api/countries/TT/applications/{applicationId}", ct);
        var paidAt = detail.GetProperty("payment").GetProperty("completedAt").GetDateTimeOffset();
        var report = await tt.GetFromJsonAsync<JsonElement>("/api/countries/TT/reports/operations", ct);
        var standard = report.GetProperty("targets").EnumerateArray().Single(r => r.GetProperty("tier").GetString() == "Standard");
        Assert.Equal(1, standard.GetProperty("withinTarget").GetInt32());
        Assert.Equal(0, standard.GetProperty("openOverdue").GetInt32());
        Assert.True(paidAt > DateTimeOffset.UtcNow.AddHours(-1));

        var refund = await tt.PostAsJsonAsync($"/api/countries/TT/applications/{applicationId}/payment/refund", new { amount = 10m, reason = "Duplicate fee line (synthetic)" }, ct);
        refund.EnsureSuccessStatusCode();
        var tooMuch = await tt.PostAsJsonAsync($"/api/countries/TT/applications/{applicationId}/payment/refund", new { amount = amount, reason = "More than is left" }, ct);
        Assert.Equal(HttpStatusCode.BadRequest, tooMuch.StatusCode);

        var payment = await PilotStack.WaitForAsync(PaymentAsync, p => p.GetProperty("status").GetString() == "PartiallyRefunded", "refund webhook");
        Assert.Equal(10m, payment.GetProperty("refundedAmount").GetDecimal());

        (await sim.PostAsync($"/payments/v1/checkouts/{checkouts["TT"]}/dispute?outcome=opened", null, ct)).EnsureSuccessStatusCode();
        await PilotStack.WaitForAsync(PaymentAsync, p => p.GetProperty("status").GetString() == "Disputed", "dispute opened");
        var noRefund = await tt.PostAsJsonAsync($"/api/countries/TT/applications/{applicationId}/payment/refund", new { amount = 1m, reason = "During a dispute" }, ct);
        Assert.Equal(HttpStatusCode.Conflict, noRefund.StatusCode);
        (await sim.PostAsync($"/payments/v1/checkouts/{checkouts["TT"]}/dispute?outcome=lost", null, ct)).EnsureSuccessStatusCode();
        await PilotStack.WaitForAsync(PaymentAsync, p => p.GetProperty("status").GetString() == "ChargedBack", "chargeback");

        // A chargeback does not change the decision on its own.
        await TravellerFlow.WaitForStatusAsync(home, "TT", "Granted", ct);
    }
}
