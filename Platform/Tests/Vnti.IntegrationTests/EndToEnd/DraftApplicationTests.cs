using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Npgsql;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// ADR-083: an application that was not paid is the traveller's draft: changed, discarded or replaced at will, not in
/// the officers' queue, and open again when a payment arrives after it was discarded, unless there is another one by then
/// (ADR-084). One application at a time stays.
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
        var email = $"draft-{Guid.NewGuid():N}@example.test";
        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, sim, email, ct));
        await TravellerFlow.ActivateProfileAsync(home, "Omar", $"Draft{Guid.NewGuid():N}"[..14], "DRAFT00001", ct);
        var supervisor = await TravellerFlow.SignedInAsync(stack, "JM", "supervisor@jm.vnti.test");

        Task<HttpResponseMessage> SubmitAsync() => home.PostAsJsonAsync("/api/traveller/submissions", new { consentGiven = true, items = new[] { new { destination = "JM", productCode = "JM-PRECLEARANCE", expedited = false, answers = TravellerFlow.Answers } } }, ct);
        async Task<JsonElement> OnlyAsync() => Assert.Single((await home.GetFromJsonAsync<JsonElement>("/api/traveller/submissions", ct)).EnumerateArray());
        async Task<string> CheckoutAsync() => (await TravellerFlow.WaitForStatusAsync(home, "JM", "PaymentRequired", ct)).Single().GetProperty("checkoutUrl").GetString()!.Split('/').Last();
        async Task<int> QueueAsync(string filter = "") => (await supervisor.GetFromJsonAsync<JsonElement>($"/api/countries/JM/applications{filter}", ct)).GetArrayLength();

        Task MailAsync(string subject) => PilotStack.WaitForAsync(() => sim.GetFromJsonAsync<JsonElement>($"/notifications/v1/messages?to={Uri.EscapeDataString(email)}", ct),
            m => m.EnumerateArray().Any(x => x.GetProperty("subject").GetString() == subject), $"the e-mail '{subject}'");
        async Task<long> SqlAsync(string sql)
        {
            await using var connection = new NpgsqlConnection(stack.NodeDatabases["JM"]);
            await connection.OpenAsync(ct);
            await using var command = new NpgsqlCommand(sql, connection);
            return Convert.ToInt64(await command.ExecuteScalarAsync(ct) ?? 0L, System.Globalization.CultureInfo.InvariantCulture);
        }

        (await SubmitAsync()).EnsureSuccessStatusCode();
        var firstCheckout = await CheckoutAsync();
        var first = await OnlyAsync();
        Assert.Equal("Draft", first.GetProperty("subStatus").GetString());
        Assert.Equal(JsonValueKind.Object, first.GetProperty("applications")[0].GetProperty("answers").ValueKind);
        Assert.Equal(0, await QueueAsync());
        Assert.Equal(1, await QueueAsync("?status=AwaitingPayment"));

        // A new one takes its place; there is still one application, so the identity check is not asked again (ADR-086).
        (await SubmitAsync()).EnsureSuccessStatusCode();
        await CheckoutAsync();
        var second = await OnlyAsync();
        Assert.NotEqual(first.GetProperty("id").GetGuid(), second.GetProperty("id").GetGuid());

        // The payment page of the first was still open in another tab: the second stays, and finance sees the payment.
        (await sim.PostAsync($"/payments/v1/checkouts/{firstCheckout}/complete?outcome=paid", null, ct)).EnsureSuccessStatusCode();
        await PilotStack.WaitForAsync(async () =>
            {
                return await supervisor.GetFromJsonAsync<JsonElement>("/api/countries/JM/reports/settlement", ct);
            },
            r => r.GetProperty("reconciliation").GetProperty("issues").EnumerateArray().Any(i => i.GetProperty("issue").GetString() == "paid-after-discard" && i.GetProperty("checkoutId").GetString() == firstCheckout), "the payment of the discarded application in the settlement report");
        await MailAsync("A payment arrived for a discarded application");
        Assert.Equal(second.GetProperty("id").GetGuid(), (await OnlyAsync()).GetProperty("id").GetGuid());
        Assert.Equal(0, await QueueAsync());

        // Discarded: nothing is left, and only the owner can do it.
        var other = stack.Client("home");
        PilotStack.UseToken(other, await TravellerFlow.RegisterAndSignInAsync(other, sim, $"draft-{Guid.NewGuid():N}@example.test", ct));
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsync($"/api/traveller/submissions/{second.GetProperty("id").GetGuid()}/discard", null, ct)).StatusCode);
        (await home.PostAsync($"/api/traveller/submissions/{second.GetProperty("id").GetGuid()}/discard", null, ct)).EnsureSuccessStatusCode();
        Assert.Equal(0, (await home.GetFromJsonAsync<JsonElement>("/api/traveller/submissions", ct)).GetArrayLength());

        // The payment that arrives before the discard does the same: the case is never closed at JM.
        await TravellerFlow.ActivateProfileAsync(other, "Hala", $"Draft{Guid.NewGuid():N}"[..14], "DRAFT00002", ct);
        (await other.PostAsJsonAsync("/api/traveller/submissions", new { consentGiven = true, items = new[] { new { destination = "JM", productCode = "JM-PRECLEARANCE", expedited = false, answers = TravellerFlow.Answers } } }, ct)).EnsureSuccessStatusCode();
        var otherCheckout = (await TravellerFlow.WaitForStatusAsync(other, "JM", "PaymentRequired", ct)).Single().GetProperty("checkoutUrl").GetString()!.Split('/').Last();
        var otherId = Assert.Single((await other.GetFromJsonAsync<JsonElement>("/api/traveller/submissions", ct)).EnumerateArray()).GetProperty("id").GetGuid();
        Assert.Equal(1, await SqlAsync($"WITH paid AS (UPDATE payment_order SET status = 'Paid', completed_at = now(), version = version + 1 WHERE provider_checkout_id = '{otherCheckout}' RETURNING application_id), moved AS (UPDATE destination_application a SET status = 'InAssessment', version = version + 1 FROM paid WHERE a.id = paid.application_id RETURNING a.id) SELECT count(*) FROM moved"));
        (await other.PostAsync($"/api/traveller/submissions/{otherId}/discard", null, ct)).EnsureSuccessStatusCode();
        await PilotStack.WaitForAsync(async () => (await other.GetFromJsonAsync<JsonElement>("/api/traveller/submissions", ct)).GetArrayLength(), n => n == 1, "the paid application to stay");
        Assert.Equal(0, await SqlAsync($"SELECT count(*) FROM destination_application a JOIN payment_order o ON o.application_id = a.id WHERE a.status = 'Withdrawn' AND o.provider_checkout_id = '{otherCheckout}'"));

        // ADR-086: after a discard the next application is a new one, with its own identity check.
        await TravellerFlow.CheckIdentityAgainAsync(home, SubmitAsync, ct);

        // Paid: no draft any more, so it is neither replaced nor discarded, and officers see it.
        (await SubmitAsync()).EnsureSuccessStatusCode();
        await CheckoutAsync();
        var third = (await OnlyAsync()).GetProperty("id").GetGuid();
        var thirdCheckout = await CheckoutAsync();
        // Discarded and then paid from a page that was still open: no other application, so it is open again as paid.
        (await home.PostAsync($"/api/traveller/submissions/{third}/discard", null, ct)).EnsureSuccessStatusCode();
        Assert.Equal(0, (await home.GetFromJsonAsync<JsonElement>("/api/traveller/submissions", ct)).GetArrayLength());
        await PilotStack.WaitForAsync(() => SqlAsync($"SELECT count(*) FROM destination_application a JOIN payment_order o ON o.application_id = a.id WHERE a.discarded AND o.provider_checkout_id = '{thirdCheckout}'"), n => n == 1, "the discard at JM");
        (await sim.PostAsync($"/payments/v1/checkouts/{thirdCheckout}/complete?outcome=paid", null, ct)).EnsureSuccessStatusCode();
        await PilotStack.WaitForAsync(async () => (await home.GetFromJsonAsync<JsonElement>("/api/traveller/submissions", ct)).GetArrayLength(), n => n == 1, "the application to be open again");
        Assert.Equal(third, (await OnlyAsync()).GetProperty("id").GetGuid());
        await MailAsync("Your application is open again");
        await PilotStack.WaitForAsync(() => QueueAsync(), n => n == 2, "the paid applications in the queue");
        await PilotStack.WaitForAsync(OnlyAsync, s => s.GetProperty("subStatus").GetString() != "Draft", "no draft any more");
        Assert.Equal(HttpStatusCode.Conflict, (await SubmitAsync()).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await home.PostAsync($"/api/traveller/submissions/{(await OnlyAsync()).GetProperty("id").GetGuid()}/discard", null, ct)).StatusCode);
    }

    /// <summary>ADR-084 with the fee due inside the workflow (FR-PAY-012): the closed run waits for the payment again and goes on from there.</summary>
    [Fact]
    public async Task A_late_payment_resumes_a_run_that_waited_for_it()
    {
        await using var stack = await PilotStack.StartAsync(postgres, TravellerFlow.CountryPacks);
        var ct = TestContext.Current.CancellationToken;
        var home = stack.Client("home");
        var sim = stack.Client("simulators");
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");
        await TravellerFlow.PublishHomeApprovalVersionAsync(stack, "JM", definition =>
        {
            definition["feeDue"] = "workflow";
            definition["validityDays"] = 77; // tells this version apart at the home service
            var steps = definition["workflow"]!["steps"]!.AsArray();
            steps.Insert(0, JsonNode.Parse($$"""{ "id": "fee", "type": "activity", "activity": "payment", "next": "{{steps[0]!["id"]!.GetValue<string>()}}" }"""));
        }, ct);
        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, sim, $"draft-{Guid.NewGuid():N}@example.test", ct));
        await TravellerFlow.ActivateProfileAsync(home, "Omar", $"Draft{Guid.NewGuid():N}"[..14], "DRAFT00003", ct, nationality: "JAM");
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/api/traveller/submissions/first-approval", ct),
            p => p.GetProperty("publication") is { ValueKind: JsonValueKind.Object } publication && publication.GetProperty("validityDays").GetInt32() == 77, "the new version at the home service");
        (await home.PostAsJsonAsync("/api/traveller/submissions", new { consentGiven = true, items = new[] { new { destination = "TT", productCode = "TT-PRECLEARANCE", expedited = false, answers = TravellerFlow.Answers } } }, ct)).EnsureSuccessStatusCode();
        async Task<Dictionary<string, JsonElement>> LinesAsync() => (await home.GetFromJsonAsync<JsonElement>("/api/traveller/submissions", ct)).EnumerateArray().SelectMany(s => s.GetProperty("applications").EnumerateArray()).ToDictionary(a => a.GetProperty("role").GetString()!);
        var lines = await PilotStack.WaitForAsync(LinesAsync, l => l.TryGetValue("HomeApproval", out var gate) && gate.GetProperty("status").GetString() == "PaymentRequired", "the fee at the payment step");
        var checkout = lines["HomeApproval"].GetProperty("checkoutUrl").GetString()!.Split('/').Last();
        var id = Assert.Single((await home.GetFromJsonAsync<JsonElement>("/api/traveller/submissions", ct)).EnumerateArray()).GetProperty("id").GetGuid();

        (await home.PostAsync($"/api/traveller/submissions/{id}/discard", null, ct)).EnsureSuccessStatusCode();
        await PilotStack.WaitForAsync(() => ScalarAsync("SELECT count(*) FROM workflow_wait WHERE event_name = 'paymentConfirmed' AND status = 'Cancelled'"), n => n == 1, "the closed run");
        (await sim.PostAsync($"/payments/v1/checkouts/{checkout}/complete?outcome=paid", null, ct)).EnsureSuccessStatusCode();

        lines = await PilotStack.WaitForAsync(LinesAsync, l => l.Count == 2, "the application to be open again");
        Assert.NotEqual("Withdrawn", lines["Destination"].GetProperty("status").GetString());
        await PilotStack.WaitForAsync(() => ScalarAsync("SELECT count(*) FROM workflow_instance i JOIN destination_application a ON a.id = i.application_id WHERE (a.status = 'UnderReview' AND i.status = 'WaitingHuman') OR a.status = 'Granted'"), n => n == 1, "the run to go on after the payment");
        Assert.Equal(1, await ScalarAsync("SELECT count(*) FROM workflow_instance"));

        async Task<long> ScalarAsync(string sql)
        {
            await using var connection = new NpgsqlConnection(stack.NodeDatabases["JM"]);
            await connection.OpenAsync(ct);
            await using var command = new NpgsqlCommand(sql, connection);
            return (long)(await command.ExecuteScalarAsync(ct))!;
        }
    }
}
