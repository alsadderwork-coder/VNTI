using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Vnti.Api.Common;
using Vnti.Simulation.Api;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// ADR-035: the destination's workflow asks the traveller's home service for the card after a grant; the home
/// service issues the card. ADR-082: the traveller orders the printed card with a delivery address once every country has
/// decided, follows it, orders again, and gets a link that adds the card to the phone's wallet.
/// Synthetic data only.
/// </summary>
public sealed class CardIssuanceTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Grant_runs_the_card_step_the_home_issues_the_card_and_the_traveller_orders_it_printed_to_an_address()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var home = stack.Client("home");
        var sim = stack.Client("simulators");
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");

        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, sim, $"card-{Guid.NewGuid():N}@example.test", ct));
        var passport = $"CD{Random.Shared.Next(1000000, 9999999)}";
        await TravellerFlow.ActivateProfileAsync(home, "Nadia", $"Card{Guid.NewGuid():N}"[..12], passport, ct);

        object Order(string? line1) => new { delivery = new { addressLine1 = line1, city = "Kingston", country = "JAM", phone = "+1 876 555 0100" } };
        Task<HttpResponseMessage> OrderAsync(string? line1 = "12 Hope Road") => home.PostAsJsonAsync("/api/traveller/card/orders", Order(line1), ct);
        Task<HttpResponseMessage> PhoneWalletAsync(bool consent) => home.PostAsJsonAsync("/api/traveller/card/phone-wallet", new { consentGiven = consent, language = "en" }, ct);

        // No card before a grant, so nothing to print or to add to a phone's wallet.
        Assert.Equal(JsonValueKind.Null, (await home.GetFromJsonAsync<JsonElement>("/api/traveller/card", ct)).GetProperty("card").ValueKind);
        Assert.Equal(HttpStatusCode.Conflict, (await OrderAsync()).StatusCode);

        // JM's workflow: review (human task), then the card step, then end.
        await TravellerFlow.ApplyAndPayAsync(home, sim, ["JM"], ct);
        var officer = await TravellerFlow.SignedInAsync(stack, "JM", "officer@jm.vnti.test");
        var cases = await PilotStack.WaitForAsync(() => officer.GetFromJsonAsync<JsonElement>("/api/countries/JM/applications?status=UnderReview", ct), q => q.GetArrayLength() == 1, "JM case under review");
        var caseId = cases[0].GetProperty("id").GetGuid();
        (await officer.PostAsync($"/api/countries/JM/applications/{caseId}/claim", null, ct)).EnsureSuccessStatusCode();
        (await officer.PostAsJsonAsync($"/api/countries/JM/applications/{caseId}/decision", new { outcome = "Grant", reasonCode = "criteria-met", reasonText = (string?)null }, ct)).EnsureSuccessStatusCode();
        await TravellerFlow.WaitForStatusAsync(home, "JM", "Granted", ct);

        // The node recorded the step after the decision; the home issued the card and printed nothing.
        var detail = await PilotStack.WaitForAsync(
            () => officer.GetFromJsonAsync<JsonElement>($"/api/countries/JM/applications/{caseId}", ct),
            d => d.GetProperty("checks").EnumerateArray().Any(c => c.GetProperty("checkKind").GetString() == "cardIssuance"),
            "card step recorded");
        Assert.Contains(detail.GetProperty("checks").EnumerateArray(), c => c.GetProperty("checkKind").GetString() == "cardIssuance" && c.GetProperty("resultCode").GetString() == "requested");
        var card = (await PilotStack.WaitForAsync(
            () => home.GetFromJsonAsync<JsonElement>("/api/traveller/card", ct),
            c => c.GetProperty("card").ValueKind == JsonValueKind.Object && c.GetProperty("card").GetProperty("canOrder").GetBoolean(),
            "card issued")).GetProperty("card");
        var number = card.GetProperty("cardNumber").GetString()!;
        Assert.StartsWith("VNTI-JM-", number, StringComparison.Ordinal);
        Assert.Equal(13 + 3, number.Length);
        Assert.Equal(1, card.GetProperty("cardVersion").GetInt32());
        Assert.True(card.GetProperty("physicalCards").GetBoolean());
        Assert.Equal(0, card.GetProperty("printOrders").GetArrayLength());
        Assert.DoesNotContain(CardPrint.Orders.Values, o => o.Request.CardNumber == number);

        // The phone's wallet: only with consent, and the link carries what the traveller was told.
        Assert.Equal(HttpStatusCode.BadRequest, (await PhoneWalletAsync(consent: false)).StatusCode);
        var link = (await (await PhoneWalletAsync(consent: true)).Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("url").GetString()!;
        var pass = await (await sim.GetAsync(new Uri(link).PathAndQuery, ct)).Content.ReadAsStringAsync(ct);
        Assert.Contains(number, pass, StringComparison.Ordinal);
        Assert.DoesNotContain(passport, pass, StringComparison.Ordinal);

        // An order needs an address; with one, the bureau gets it.
        Assert.Equal(HttpStatusCode.BadRequest, (await OrderAsync(line1: null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await OrderAsync()).StatusCode);
        card = (await home.GetFromJsonAsync<JsonElement>("/api/traveller/card", ct)).GetProperty("card");
        Assert.False(card.GetProperty("canOrder").GetBoolean());
        Assert.Equal("open-order", card.GetProperty("orderBlocked").GetString());
        var firstOrder = card.GetProperty("printOrders")[0];
        Assert.Equal("first-issue", firstOrder.GetProperty("reason").GetString());
        Assert.Equal("Submitted", firstOrder.GetProperty("status").GetString());
        Assert.Equal("12 Hope Road", firstOrder.GetProperty("delivery").GetProperty("addressLine1").GetString());

        // The bureau got the card content: the granted destination, the full passport number, no photo or answers.
        var order = CardPrint.Orders.Values.Single(o => o.Request.CardNumber == number);
        Assert.Equal("JM", order.Country);
        Assert.Equal(passport, order.Request.DocumentNumber);
        Assert.Equal(["JM"], order.Request.Destinations.Select(d => d.Country).ToArray());
        Assert.Equal(new PrintOrderDelivery("12 Hope Road", null, "Kingston", null, null, "JAM", "+1 876 555 0100"), order.Request.Delivery);

        // The passport number and the address are not readable in the database.
        await using (var connection = new NpgsqlConnection(stack.VaultDatabase))
        {
            await connection.OpenAsync(ct);
            await using var read = new NpgsqlCommand("SELECT content_json FROM card_print_order", connection);
            Assert.StartsWith("v1:", (string)(await read.ExecuteScalarAsync(ct))!, StringComparison.Ordinal);
        }

        // While one worker is refreshing the order (its transaction is open), the card page still opens with the last known
        // state and the home job still completes; neither waits, and neither fails as a concurrent change.
        await using (var connection = new NpgsqlConnection(stack.VaultDatabase))
        {
            await connection.OpenAsync(ct);
            await using var refreshing = await connection.BeginTransactionAsync(ct);
            await using (var update = new NpgsqlCommand("UPDATE card_print_order SET version = version + 1", connection, refreshing))
            {
                Assert.Equal(1, await update.ExecuteNonQueryAsync(ct));
            }

            var page = await home.GetAsync("/api/traveller/card", ct).WaitAsync(TimeSpan.FromSeconds(20), ct);
            Assert.Equal(HttpStatusCode.OK, page.StatusCode);
            var shown = (await page.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("card").GetProperty("printOrders")[0];
            Assert.Equal("Submitted", shown.GetProperty("status").GetString());
            await stack.Home.Services.GetRequiredService<HomeJobsWorker>().RunOnceAsync(ct).WaitAsync(TimeSpan.FromSeconds(20), ct);
            await refreshing.CommitAsync(ct);
        }

        // A second print while one is open is refused; the bureau delivers and the home job reads the state.
        Assert.Equal(HttpStatusCode.Conflict, (await OrderAsync()).StatusCode);
        (await sim.PostAsync($"/print/v1/orders/{order.OrderId}/complete?status=delivered", null, ct)).EnsureSuccessStatusCode();
        await stack.Home.Services.GetRequiredService<HomeJobsWorker>().RunOnceAsync(ct);
        card = (await home.GetFromJsonAsync<JsonElement>("/api/traveller/card", ct)).GetProperty("card");
        Assert.Equal("Delivered", card.GetProperty("printOrders")[0].GetProperty("status").GetString());
        Assert.True(card.GetProperty("canOrder").GetBoolean());

        // A second order makes version 2 of the same card number.
        var reprint = await OrderAsync("14 Hope Road");
        Assert.True(reprint.IsSuccessStatusCode, await reprint.Content.ReadAsStringAsync(ct));
        card = await reprint.Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.Equal(number, card.GetProperty("cardNumber").GetString());
        Assert.Equal(2, card.GetProperty("cardVersion").GetInt32());
        var latest = card.GetProperty("printOrders")[0];
        Assert.Equal("reprint", latest.GetProperty("reason").GetString());
        Assert.Equal(2, latest.GetProperty("cardVersion").GetInt32());
        Assert.Equal(2, CardPrint.Orders.Values.Count(o => o.Request.CardNumber == number));
    }

    [Fact]
    public async Task A_refusal_skips_the_card_step_and_issues_no_card()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var home = stack.Client("home");
        var sim = stack.Client("simulators");
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");

        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, sim, $"card-no-{Guid.NewGuid():N}@example.test", ct));
        await TravellerFlow.ActivateProfileAsync(home, "Omar", $"Nocard{Guid.NewGuid():N}"[..12], $"NC{Random.Shared.Next(1000000, 9999999)}", ct);
        await TravellerFlow.ApplyAndPayAsync(home, sim, ["JM"], ct);
        var officer = await TravellerFlow.SignedInAsync(stack, "JM", "officer@jm.vnti.test");
        var cases = await PilotStack.WaitForAsync(() => officer.GetFromJsonAsync<JsonElement>("/api/countries/JM/applications?status=UnderReview", ct), q => q.GetArrayLength() == 1, "JM case under review");
        var caseId = cases[0].GetProperty("id").GetGuid();
        (await officer.PostAsync($"/api/countries/JM/applications/{caseId}/claim", null, ct)).EnsureSuccessStatusCode();
        (await officer.PostAsJsonAsync($"/api/countries/JM/applications/{caseId}/decision", new { outcome = "Refuse", reasonCode = "documents-insufficient", reasonText = "Purpose of travel not supported (synthetic)." }, ct)).EnsureSuccessStatusCode();
        await TravellerFlow.WaitForStatusAsync(home, "JM", "Refused", ct);

        await PilotStack.WaitForAsync(
            () => officer.GetFromJsonAsync<JsonElement>($"/api/countries/JM/applications/{caseId}", ct),
            d => d.GetProperty("checks").EnumerateArray().Any(c => c.GetProperty("checkKind").GetString() == "cardIssuance" && c.GetProperty("resultCode").GetString() == "skipped"),
            "card step skipped");
        Assert.Equal(JsonValueKind.Null, (await home.GetFromJsonAsync<JsonElement>("/api/traveller/card", ct)).GetProperty("card").ValueKind);
    }
}
