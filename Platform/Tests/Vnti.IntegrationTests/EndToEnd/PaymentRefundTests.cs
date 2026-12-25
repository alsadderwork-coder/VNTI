using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;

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
        await using var stack = await PilotStack.StartAsync(postgres, TravellerFlow.CountryPacks);
        var ct = TestContext.Current.CancellationToken;
        var home = stack.Client("home-tt"); // ADR-051: a visitor applying to TT is hosted by TT
        var sim = stack.Client("simulators");
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");
        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, sim, $"refund-{Guid.NewGuid():N}@example.test", ct));
        await TravellerFlow.ActivateProfileAsync(home, "Hala", $"Refund{Guid.NewGuid():N}"[..12], $"RF{Random.Shared.Next(1000000, 9999999)}", ct);
        // ADR-074 as amended: the payment is TT's home approval fee, charged by TT as this visitor's primary country.
        var checkouts = await TravellerFlow.ApplyAndPayAsync(home, sim, ["TT"], ct, payments: 1);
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

    /// <summary>
    /// A refund asked for while the provider's webhook is changing the same payment waits for it and is then judged on
    /// the new amounts; it is not refused as a concurrent change. The test plays the webhook with its own transaction,
    /// so the two meet every time.
    /// </summary>
    [Fact]
    public async Task Refund_request_waits_for_a_webhook_that_is_changing_the_payment()
    {
        await using var stack = await PilotStack.StartAsync(postgres, TravellerFlow.CountryPacks);
        var ct = TestContext.Current.CancellationToken;
        var home = stack.Client("home-tt"); // ADR-051: a visitor applying to TT is hosted by TT
        var sim = stack.Client("simulators");
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");
        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, sim, $"refund-{Guid.NewGuid():N}@example.test", ct));
        await TravellerFlow.ActivateProfileAsync(home, "Hala", $"Refund{Guid.NewGuid():N}"[..12], $"RF{Random.Shared.Next(1000000, 9999999)}", ct);
        // ADR-074 as amended: the payment is TT's home approval fee, charged by TT as this visitor's primary country.
        await TravellerFlow.ApplyAndPayAsync(home, sim, ["TT"], ct, payments: 1);
        await TravellerFlow.WaitForStatusAsync(home, "TT", "Granted", ct);
        var tt = await TravellerFlow.SignedInAsync(stack, "TT", "supervisor@tt.vnti.test");
        var applicationId = (await tt.GetFromJsonAsync<JsonElement>("/api/countries/TT/applications", ct))[0].GetProperty("id").GetGuid();

        // Meanwhile all but 5 of the payment is refunded: 6 is then too much, and 5 is accepted and confirmed by the provider.
        Assert.Equal(HttpStatusCode.BadRequest, await RefundDuringWebhookAsync(6m));
        Assert.Equal(HttpStatusCode.OK, await RefundDuringWebhookAsync(5m));
        var detail = await PilotStack.WaitForAsync(
            () => tt.GetFromJsonAsync<JsonElement>($"/api/countries/TT/applications/{applicationId}", ct),
            d => d.GetProperty("payment").GetProperty("status").GetString() == "Refunded",
            "the rest to be refunded");
        Assert.Equal(detail.GetProperty("payment").GetProperty("amount").GetDecimal(), detail.GetProperty("payment").GetProperty("refundedAmount").GetDecimal());

        async Task<HttpStatusCode> RefundDuringWebhookAsync(decimal amount)
        {
            await using var connection = new NpgsqlConnection(stack.NodeDatabases["TT"]);
            await connection.OpenAsync(ct);
            await using var webhook = await connection.BeginTransactionAsync(ct);
            await using (var update = new NpgsqlCommand("UPDATE payment_order SET refunded_amount = amount - 5, refund_requested_amount = amount - 5, status = 'PartiallyRefunded', version = version + 1 WHERE application_id = @application", connection, webhook))
            {
                update.Parameters.AddWithValue("application", applicationId);
                Assert.Equal(1, await update.ExecuteNonQueryAsync(ct));
            }

            var request = tt.PostAsJsonAsync($"/api/countries/TT/applications/{applicationId}/payment/refund", new { amount, reason = "Asked during a webhook" }, ct);
            await PilotStack.WaitForAsync(async () =>
            {
                // Not pg_stat_activity: inside a transaction it keeps its first answer, without a connection opened later.
                await using var waiting = new NpgsqlCommand("SELECT count(*) FROM pg_locks WHERE NOT granted AND pg_backend_pid() = ANY(pg_blocking_pids(pid))", connection, webhook);
                return (long)(await waiting.ExecuteScalarAsync(ct))!;
            }, blocked => blocked > 0, "the refund request to wait for the webhook");
            await webhook.CommitAsync(ct);
            using var response = await request;
            return response.StatusCode;
        }
    }
}
