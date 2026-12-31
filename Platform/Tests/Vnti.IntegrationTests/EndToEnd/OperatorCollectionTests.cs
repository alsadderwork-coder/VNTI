using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Vnti.Api.Common.Operator;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// ADR-073: with operator collection, the node's checkout is opened by the operator service on its own merchant; the
/// provider's events reach the operator, which keeps the fee lines in its ledger and forwards each event to the node,
/// signed as the node's own provider would sign it, so the case moves on as before. The operator then prepares a
/// statement of what it owes the country and records the transfer. Its published shared content reaches the home
/// services only when signed with the key they pin.
/// </summary>
public sealed class OperatorCollectionTests(PostgresFixture postgres)
{
    [Fact]
    public async Task The_operator_collects_forwards_the_payment_to_the_node_and_settles_with_the_country()
    {
        await using var stack = await PilotStack.StartAsync(postgres, TravellerFlow.CountryPacks, operatorCollection: true);
        var ct = TestContext.Current.CancellationToken;
        var home = stack.Client("home-tt"); // ADR-051: a visitor applying to TT is hosted by TT
        var sim = stack.Client("simulators");
        var operatorApi = stack.Client("operator");
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");
        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, sim, $"operator-{Guid.NewGuid():N}@example.test", ct));
        await TravellerFlow.ActivateProfileAsync(home, "Hala", $"Oper{Guid.NewGuid():N}"[..12], $"OP{Random.Shared.Next(1000000, 9999999)}", ct);
        // ADR-074 as amended: the payment is TT's home approval fee, charged by TT as this visitor's primary country.
        (await home.PostAsJsonAsync("/api/traveller/submissions", new
        {
            consentGiven = true,
            items = new[] { new { destination = "TT", productCode = "TT-PRECLEARANCE", expedited = false, answers = TravellerFlow.Answers } },
        }, ct)).EnsureSuccessStatusCode();

        // The checkout the traveller is sent to belongs to the operator merchant.
        var drafts = await TravellerFlow.WaitForStatusAsync(home, "TT", "PaymentRequired", ct);
        var checkoutId = drafts.Single(d => d.GetProperty("destination").GetString() == "TT").GetProperty("checkoutUrl").GetString()!.Split('/').Last();
        var staff = await SignInAsync(operatorApi, "admin@operator.vnti.test", ct);
        var payments = await staff.GetFromJsonAsync<JsonElement>("/operator/v1/staff/payments?country=TT", ct);
        var payment = payments.GetProperty("items").EnumerateArray().Single();
        Assert.Equal(checkoutId, payment.GetProperty("checkoutId").GetString());
        Assert.Equal("open", payment.GetProperty("status").GetString());
        Assert.StartsWith("TT-", payment.GetProperty("applicationNumber").GetString(), StringComparison.Ordinal);
        Assert.NotEmpty(payment.GetProperty("lines").EnumerateArray());

        // Paid at the provider: the operator records it, forwards it, and the node starts its review.
        (await sim.PostAsync($"/payments/v1/checkouts/{checkoutId}/complete?outcome=paid", null, ct)).EnsureSuccessStatusCode();
        await PilotStack.WaitForAsync(
            () => staff.GetFromJsonAsync<JsonElement>("/operator/v1/staff/payments?country=TT", ct),
            p => p.GetProperty("items")[0].GetProperty("status").GetString() == "paid", "operator payment paid");
        var forwarder = stack.Operator!.Services.GetRequiredService<OperatorEventForwarder>();
        Assert.Equal(1, await forwarder.ForwardPendingAsync(ct));
        await TravellerFlow.WaitForStatusAsync(home, "TT", "Granted", ct);
        Assert.Equal(0, await forwarder.ForwardPendingAsync(ct));

        // What the operator owes TT, as a statement, then the transfer.
        var open = (await staff.GetFromJsonAsync<JsonElement>("/operator/v1/staff/settlement/open", ct)).EnumerateArray().Single(o => o.GetProperty("country").GetString() == "TT");
        var owed = open.GetProperty("governmentNet").GetDecimal();
        Assert.True(owed > 0);
        var prepared = await (await staff.PostAsJsonAsync("/operator/v1/staff/settlement/statements", new { country = "TT", currency = open.GetProperty("currency").GetString() }, ct)).Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.Equal("prepared", prepared.GetProperty("status").GetString());
        Assert.Equal(64, prepared.GetProperty("digest").GetString()!.Length);
        var id = prepared.GetProperty("id").GetGuid();
        var wrong = await staff.PostAsJsonAsync($"/operator/v1/staff/settlement/statements/{id}/transfer", new { reference = "BANK-1", transferredOn = DateTime.UtcNow.ToString("yyyy-MM-dd"), amount = owed + 1 }, ct);
        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        (await staff.PostAsJsonAsync($"/operator/v1/staff/settlement/statements/{id}/transfer", new { reference = "BANK-1", transferredOn = DateTime.UtcNow.ToString("yyyy-MM-dd"), amount = owed }, ct)).EnsureSuccessStatusCode();
        var settled = await staff.GetFromJsonAsync<JsonElement>($"/operator/v1/staff/settlement/statements/{id}", ct);
        Assert.Equal("settled", settled.GetProperty("status").GetString());
        Assert.DoesNotContain((await staff.GetFromJsonAsync<JsonElement>("/operator/v1/staff/settlement/open", ct)).EnumerateArray(), o => o.GetProperty("country").GetString() == "TT");

        // A node call without the country's signature is refused.
        var unsigned = await operatorApi.PostAsJsonAsync("/operator/v1/checkouts", new { orderId = Guid.NewGuid() }, ct);
        Assert.Equal(HttpStatusCode.Unauthorized, unsigned.StatusCode);
    }

    [Fact]
    public async Task Published_shared_content_reaches_the_home_services_and_the_content_editor_cannot_see_payments()
    {
        await using var stack = await PilotStack.StartAsync(postgres, TravellerFlow.CountryPacks, operatorCollection: true);
        var ct = TestContext.Current.CancellationToken;
        var operatorApi = stack.Client("operator");
        var editor = await SignInAsync(operatorApi, "content@operator.vnti.test", ct);
        Assert.Equal(HttpStatusCode.Forbidden, (await editor.GetAsync("/operator/v1/staff/payments", ct)).StatusCode);

        var home = stack.Client("home");
        Assert.Equal(HttpStatusCode.NoContent, (await home.GetAsync("/shared-content", ct)).StatusCode);

        (await editor.PutAsJsonAsync("/operator/v1/staff/content/draft", new
        {
            hero = new { title = new Dictionary<string, string> { ["en"] = "Pre-cleared travel", ["ar"] = "سفر بموافقة مسبقة" } },
            steps = new[] { new { title = new Dictionary<string, string> { ["en"] = "Build your profile" } } },
            questions = Array.Empty<object>(),
            notices = new[] { new { title = new Dictionary<string, string> { ["en"] = "Synthetic notice" }, level = "warning" } },
        }, ct)).EnsureSuccessStatusCode();
        (await editor.PostAsJsonAsync("/operator/v1/staff/content/publish", new { changeNote = "First version" }, ct)).EnsureSuccessStatusCode();

        var sync = stack.Homes["JM"].Services.GetRequiredService<SharedContentSync>();
        Assert.Equal(1, await sync.SyncOnceAsync(ct));
        var shown = await home.GetFromJsonAsync<JsonElement>("/shared-content", ct);
        Assert.Equal(1, shown.GetProperty("version").GetInt32());
        Assert.Equal("Pre-cleared travel", shown.GetProperty("content").GetProperty("hero").GetProperty("title").GetProperty("en").GetString());
        Assert.Equal("warning", shown.GetProperty("content").GetProperty("notices")[0].GetProperty("level").GetString());

        // ADR-098: terms are published with their version; an application that agreed to an older text is refused.
        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, stack.Client("simulators"), $"terms-{Guid.NewGuid():N}@example.test", ct));
        async Task<string> ApplyAsync(int agreed) => await (await home.PostAsJsonAsync("/api/traveller/submissions", new { consentGiven = true, termsVersion = agreed, items = new[] { new { destination = "JM", productCode = "JM-PRECLEARANCE", expedited = false } } }, ct)).Content.ReadAsStringAsync(ct);
        async Task PublishTermsAsync(string text, string note)
        {
            (await editor.PutAsJsonAsync("/operator/v1/staff/content/draft", new { terms = new { text = new Dictionary<string, string> { ["en"] = text } } }, ct)).EnsureSuccessStatusCode();
            (await editor.PostAsJsonAsync("/operator/v1/staff/content/publish", new { changeNote = note }, ct)).EnsureSuccessStatusCode();
            await sync.SyncOnceAsync(ct);
        }

        Assert.DoesNotContain("terms-changed", await ApplyAsync(0), StringComparison.Ordinal);
        await PublishTermsAsync("## Fees\nFees are not refunded.", "Terms");
        Assert.Contains("terms-changed", await ApplyAsync(0), StringComparison.Ordinal);
        var terms = (await home.GetFromJsonAsync<JsonElement>("/shared-content", ct)).GetProperty("content").GetProperty("terms");
        Assert.Equal(2, terms.GetProperty("version").GetInt32());
        await PublishTermsAsync("## Fees\nFees are not refunded.", "The same terms again");
        Assert.DoesNotContain("terms-changed", await ApplyAsync(2), StringComparison.Ordinal);
    }

    private static async Task<HttpClient> SignInAsync(HttpClient client, string email, CancellationToken ct)
    {
        PilotStack.UseToken(client, await PilotStack.SignInAsync(client, "/auth/v1/login", email, PilotStack.Password));
        _ = ct;
        return client;
    }
}
