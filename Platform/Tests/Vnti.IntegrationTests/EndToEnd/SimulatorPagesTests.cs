using System.Net.Http.Json;
using System.Text.Json;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// The simulator's provider pages (ADR-056): the hosted checkout never posts card fields and completes once, and the
/// government consoles reach the node through the same signed callbacks as the API routes, which the node accepts.
/// </summary>
public sealed class SimulatorPagesTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Checkout_page_posts_only_the_outcome_and_completes_once()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var sim = stack.Client("simulators");
        var created = await (await sim.PostAsJsonAsync("/payments/v1/checkouts", new
        {
            orderId = Guid.NewGuid(), amount = 4250m, currency = "JMD", description = "Synthetic order", returnUrl = "/", webhookUrl = "http://127.0.0.1:9/hook", merchant = "JM",
        }, ct)).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>(ct);
        var id = created.GetProperty("checkoutId").GetString()!;

        var page = await sim.GetStringAsync($"/pay/{id}", ct);
        Assert.Contains("SimPay", page, StringComparison.Ordinal);
        Assert.Contains("9000 0000 0000 0003", page, StringComparison.Ordinal);
        Assert.Contains("id=\"number\"", page, StringComparison.Ordinal);
        Assert.DoesNotContain("name=\"number\"", page, StringComparison.Ordinal);
        Assert.DoesNotContain("name=\"cvc\"", page, StringComparison.Ordinal);

        (await sim.PostAsync($"/pay/{id}", new FormUrlEncodedContent([new("outcome", "declined")]), ct)).EnsureSuccessStatusCode();
        (await sim.PostAsync($"/pay/{id}", new FormUrlEncodedContent([new("outcome", "paid")]), ct)).EnsureSuccessStatusCode();
        Assert.Contains("did not go through", await sim.GetStringAsync($"/pay/{id}", ct), StringComparison.Ordinal);
        Assert.Contains(id, await sim.GetStringAsync("/payments", ct), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_paid_checkout_names_itself_in_the_return_address_and_a_declined_one_does_not()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var sim = stack.Client("simulators");
        foreach (var (outcome, paid) in new[] { ("paid", true), ("declined", false) })
        {
            var created = await (await sim.PostAsJsonAsync("/payments/v1/checkouts", new
            {
                orderId = Guid.NewGuid(), amount = 200m, currency = "TTD", description = "Synthetic order", returnUrl = "/", webhookUrl = "http://127.0.0.1:9/hook", merchant = "TT",
            }, ct)).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>(ct);
            var id = created.GetProperty("checkoutId").GetString()!;

            var back = (await sim.PostAsync($"/pay/{id}", new FormUrlEncodedContent([new("outcome", outcome)]), ct)).EnsureSuccessStatusCode();
            Assert.Equal(paid ? $"?paid={id}" : string.Empty, back.RequestMessage!.RequestUri!.Query);
        }
    }

    [Fact]
    public async Task Government_consoles_send_signed_feeds_the_node_accepts()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var sim = stack.Client("simulators");
        var passport = $"SP{Random.Shared.Next(1000000, 9999999)}";

        var border = await (await sim.PostAsync("/border-console/JM/crossing", new FormUrlEncodedContent(
        [
            new("documentNumber", passport), new("issuingCountry", "KEN"), new("direction", "Entry"), new("checkpoint", "JM-AIRPORT-1"),
            new("at", DateTime.UtcNow.AddMinutes(-10).ToString("yyyy-MM-ddTHH:mm", System.Globalization.CultureInfo.InvariantCulture)), new("timeZone", "America/Jamaica"),
        ]), ct)).EnsureSuccessStatusCode().Content.ReadAsStringAsync(ct);
        Assert.Contains($"entry KEN {passport}", border, StringComparison.Ordinal);
        Assert.Contains("HTTP 200", border, StringComparison.Ordinal);

        var airline = await (await sim.PostAsync("/border-console/JM/airline", new FormUrlEncodedContent(
        [
            new("documentNumber", passport), new("issuingCountry", "KEN"), new("flight", "SX412"), new("eventType", "Boarded"), new("timeZone", "America/Jamaica"),
        ]), ct)).EnsureSuccessStatusCode().Content.ReadAsStringAsync(ct);
        Assert.Contains("airline Boarded SX412", airline, StringComparison.Ordinal);

        // An unknown national reference: the node checks the signature first, so a 404 (not a 401) proves it accepted the caller.
        var national = await (await sim.PostAsync("/national-console/TT/revoke", new FormUrlEncodedContent(
        [
            new("number", $"UNKNOWN-{passport}"), new("status", "suspended"), new("reason", "synthetic"),
        ]), ct)).EnsureSuccessStatusCode().Content.ReadAsStringAsync(ct);
        Assert.Contains($"suspended UNKNOWN-{passport}", national, StringComparison.Ordinal);
        Assert.Contains("HTTP 404", national, StringComparison.Ordinal);
    }
}
