using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Vnti.Api.Common;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// ADR-083: an application that was not paid is the traveller's draft: changed, discarded or replaced at will, not in
/// the officers' queue, and paid back when a payment arrives after it was discarded. One application at a time stays.
/// </summary>
public sealed class DraftApplicationTests(PostgresFixture postgres)
{
    [Fact]
    public async Task An_unpaid_application_is_a_draft_until_it_is_paid()
    {
        await using var stack = await PilotStack.StartAsync(postgres, TravellerFlow.CountryPacks);
        var ct = TestContext.Current.CancellationToken;
        var home = stack.Client("home");
        var sim = stack.Client("simulators");
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");
        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, sim, $"draft-{Guid.NewGuid():N}@example.test", ct));
        await TravellerFlow.ActivateProfileAsync(home, "Omar", $"Draft{Guid.NewGuid():N}"[..14], "DRAFT00001", ct);
        var supervisor = await TravellerFlow.SignedInAsync(stack, "JM", "supervisor@jm.vnti.test");

        Task<HttpResponseMessage> SubmitAsync() => home.PostAsJsonAsync("/api/traveller/submissions", new { consentGiven = true, items = new[] { new { destination = "JM", productCode = "JM-PRECLEARANCE", expedited = false, answers = TravellerFlow.Answers } } }, ct);
        async Task<JsonElement> OnlyAsync() => Assert.Single((await home.GetFromJsonAsync<JsonElement>("/api/traveller/submissions", ct)).EnumerateArray());
        async Task<string> CheckoutAsync() => (await TravellerFlow.WaitForStatusAsync(home, "JM", "PaymentRequired", ct)).Single().GetProperty("checkoutUrl").GetString()!.Split('/').Last();
        async Task<int> QueueAsync(string filter = "") => (await supervisor.GetFromJsonAsync<JsonElement>($"/api/countries/JM/applications{filter}", ct)).GetArrayLength();

        (await SubmitAsync()).EnsureSuccessStatusCode();
        var firstCheckout = await CheckoutAsync();
        var first = await OnlyAsync();
        Assert.Equal("Draft", first.GetProperty("subStatus").GetString());
        Assert.Equal(JsonValueKind.Object, first.GetProperty("applications")[0].GetProperty("answers").ValueKind);
        Assert.Equal(0, await QueueAsync());
        Assert.Equal(1, await QueueAsync("?status=AwaitingPayment"));

        // A new one takes its place; there is still one application.
        (await SubmitAsync()).EnsureSuccessStatusCode();
        await CheckoutAsync();
        var second = await OnlyAsync();
        Assert.NotEqual(first.GetProperty("id").GetGuid(), second.GetProperty("id").GetGuid());

        // The payment page of the first was still open in another tab: that country returns the money.
        (await sim.PostAsync($"/payments/v1/checkouts/{firstCheckout}/complete?outcome=paid", null, ct)).EnsureSuccessStatusCode();
        await PilotStack.WaitForAsync(async () =>
            {
                await stack.Nodes["JM"].Services.GetRequiredService<NodeJobsWorker>().RunOnceAsync(ct);
                return await supervisor.GetFromJsonAsync<JsonElement>("/api/countries/JM/reports/settlement", ct);
            },
            r => r.GetProperty("lines").EnumerateArray().Any(l => l.GetProperty("collected").GetDecimal() > 0 && l.GetProperty("net").GetDecimal() == 0), "refund of the discarded application");
        Assert.Equal(second.GetProperty("id").GetGuid(), (await OnlyAsync()).GetProperty("id").GetGuid());
        Assert.Equal(0, await QueueAsync());

        // Discarded: nothing is left, and only the owner can do it.
        var other = stack.Client("home");
        PilotStack.UseToken(other, await TravellerFlow.RegisterAndSignInAsync(other, sim, $"draft-{Guid.NewGuid():N}@example.test", ct));
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsync($"/api/traveller/submissions/{second.GetProperty("id").GetGuid()}/discard", null, ct)).StatusCode);
        (await home.PostAsync($"/api/traveller/submissions/{second.GetProperty("id").GetGuid()}/discard", null, ct)).EnsureSuccessStatusCode();
        Assert.Equal(0, (await home.GetFromJsonAsync<JsonElement>("/api/traveller/submissions", ct)).GetArrayLength());

        // Paid: no draft any more, so it is neither replaced nor discarded, and officers see it.
        (await SubmitAsync()).EnsureSuccessStatusCode();
        (await sim.PostAsync($"/payments/v1/checkouts/{await CheckoutAsync()}/complete?outcome=paid", null, ct)).EnsureSuccessStatusCode();
        await PilotStack.WaitForAsync(() => QueueAsync(), n => n == 1, "the paid application in the queue");
        await PilotStack.WaitForAsync(OnlyAsync, s => s.GetProperty("subStatus").GetString() != "Draft", "no draft any more");
        Assert.Equal(HttpStatusCode.Conflict, (await SubmitAsync()).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await home.PostAsync($"/api/traveller/submissions/{(await OnlyAsync()).GetProperty("id").GetGuid()}/discard", null, ct)).StatusCode);
    }
}
