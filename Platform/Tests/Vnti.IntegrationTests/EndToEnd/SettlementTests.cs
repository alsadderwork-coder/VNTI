using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// FR-PAY-008 and 009: the government's fees and the platform's service fee are kept apart in the fee
/// ledger, with included tax, exemptions and pro rata refunds, and the settlement report reconciles the
/// node's orders with the payment provider's record (here: a payment the provider captured but never
/// reported by webhook).
/// </summary>
public sealed class SettlementTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Settlement_separates_platform_and_government_and_reconciles_with_the_provider()
    {
        await using var stack = await PilotStack.StartAsync(postgres, TravellerFlow.CountryPacks);
        var ct = TestContext.Current.CancellationToken;
        var home = stack.Client("home");
        var sim = stack.Client("simulators");
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");

        // ADR-074 as amended (22 December 2026): the one fee a traveller pays at application is the home approval fee of
        // the country that hosts the profile, here JM as this visitor's primary country. A version of JM's home approval
        // adds a levy Jordanians are exempt from. The platform fee (20 JMD, 15% tax included) is the operator's signed
        // schedule, not the product's (ADR-032 A4).
        var supervisor = await TravellerFlow.SignedInAsync(stack, "JM", "supervisor@jm.vnti.test");
        await TravellerFlow.PublishHomeApprovalVersionAsync(stack, "JM", definition => definition["fees"]!.AsArray().Add(JsonNode.Parse(
            """{ "code": "levy", "label": "Tourism levy", "amount": 50, "appliesWhen": "always", "accountCode": "JM-GOV-LEVY-01", "exemptNationalities": ["JOR"] }""")), ct);

        // A Jordanian traveller pays 320 (levy exempted); part of it is refunded.
        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, sim, $"settle-a-{Guid.NewGuid():N}@example.test", ct));
        await TravellerFlow.ActivateProfileAsync(home, "Omar", $"Settle{Guid.NewGuid():N}"[..14], "SETTLE0001", ct);
        await TravellerFlow.ApplyAndPayAsync(home, sim, ["JM"], ct, payments: 1);
        var queue = await PilotStack.WaitForAsync(() => supervisor.GetFromJsonAsync<JsonElement>("/api/countries/JM/applications?status=UnderReview", ct), q => q.GetArrayLength() == 1, "JM queue");
        var caseId = queue[0].GetProperty("id").GetGuid();
        (await supervisor.PostAsJsonAsync($"/api/countries/JM/applications/{caseId}/payment/refund", new { amount = 32m, reason = "Part refund (synthetic)" }, ct)).EnsureSuccessStatusCode();
        await PilotStack.WaitForAsync(() => supervisor.GetFromJsonAsync<JsonElement>($"/api/countries/JM/applications/{caseId}", ct), d => d.GetProperty("payment").GetProperty("refundedAmount").GetDecimal() == 32m, "refund confirmed");

        // A second traveller's payment is captured by the provider but its webhook never arrives.
        var second = stack.Client("home");
        PilotStack.UseToken(second, await TravellerFlow.RegisterAndSignInAsync(second, sim, $"settle-b-{Guid.NewGuid():N}@example.test", ct));
        await TravellerFlow.ActivateProfileAsync(second, "Hala", $"Settle{Guid.NewGuid():N}"[..14], "SETTLE0002", ct);
        (await second.PostAsJsonAsync("/api/traveller/submissions", new { consentGiven = true, items = new[] { new { destination = "JM", productCode = "JM-PRECLEARANCE", expedited = false, answers = TravellerFlow.Answers } } }, ct)).EnsureSuccessStatusCode();
        var drafts = await TravellerFlow.WaitForStatusAsync(second, "JM", "PaymentRequired", ct);
        var checkoutId = drafts.Single().GetProperty("checkoutUrl").GetString()!.Split('/').Last();
        (await sim.PostAsync($"/payments/v1/checkouts/{checkoutId}/complete?outcome=paid&webhook=false", null, ct)).EnsureSuccessStatusCode();

        var report = await supervisor.GetFromJsonAsync<JsonElement>("/api/countries/JM/reports/settlement", ct);
        var lines = report.GetProperty("lines").EnumerateArray().ToDictionary(l => l.GetProperty("lineCode").GetString()!);
        Assert.Equal("government", lines["application"].GetProperty("recipient").GetString());
        Assert.Equal("JM-GOV-APP-01", lines["application"].GetProperty("accountCode").GetString());
        Assert.Equal(300m, lines["application"].GetProperty("collected").GetDecimal());
        Assert.Equal(-30m, lines["application"].GetProperty("refunded").GetDecimal());
        Assert.Equal(270m, lines["application"].GetProperty("net").GetDecimal());
        var platform = lines["vnti-service-fee"];
        Assert.Equal("platform", platform.GetProperty("recipient").GetString());
        Assert.Equal("VNTI-PLT-JM", platform.GetProperty("accountCode").GetString());
        Assert.Equal(18m, platform.GetProperty("net").GetDecimal());
        Assert.Equal(2.35m, platform.GetProperty("tax").GetDecimal());
        Assert.Equal(2, lines["levy"].GetProperty("exemptions").GetInt32());
        Assert.Equal(100m, lines["levy"].GetProperty("exemptedAmount").GetDecimal());
        Assert.Equal(0m, lines["levy"].GetProperty("net").GetDecimal());

        var totals = report.GetProperty("totals").EnumerateArray().ToDictionary(t => t.GetProperty("recipient").GetString()!);
        Assert.Equal(270m, totals["government"].GetProperty("net").GetDecimal());
        Assert.Equal(18m, totals["platform"].GetProperty("net").GetDecimal());

        var reconciliation = report.GetProperty("reconciliation");
        Assert.True(reconciliation.GetProperty("providerAvailable").GetBoolean());
        Assert.Equal(2, reconciliation.GetProperty("orders").GetInt32());
        Assert.Equal(1, reconciliation.GetProperty("matched").GetInt32());
        var issue = Assert.Single(reconciliation.GetProperty("issues").EnumerateArray());
        Assert.Equal("captured-at-provider-only", issue.GetProperty("issue").GetString());
        Assert.Equal(checkoutId, issue.GetProperty("checkoutId").GetString());

        // ADR-032 A5: the operator's share, signed by node:JM, verifiable by anyone who trusts JM's root.
        var statement = await supervisor.GetFromJsonAsync<JsonElement>("/api/countries/JM/reports/settlement/platform-statement", ct);
        var registry = new Vnti.Contracts.Federation.TrustRegistry(TimeProvider.System);
        await Vnti.Contracts.Federation.TrustBundle.Parse(await File.ReadAllTextAsync(stack.Secrets.TrustBundlePath, ct)).LoadIntoAsync(registry);
        var (payload, problem) = await Vnti.Contracts.Federation.SignedDocument.VerifyAsync(
            statement.GetProperty("signed").GetString()!, Vnti.Contracts.Federation.SignedDocument.PlatformStatementType, "node:JM", registry.KeysFor("node:JM"), TimeProvider.System);
        Assert.Null(problem);
        Assert.Equal("JM", payload!.Value.GetProperty("country").GetString());
        var owed = Assert.Single(payload.Value.GetProperty("totals").EnumerateArray());
        Assert.Equal(("platform", 18m), (owed.GetProperty("recipient").GetString(), owed.GetProperty("net").GetDecimal()));
        Assert.All(payload.Value.GetProperty("lines").EnumerateArray(), l => Assert.Equal("platform", l.GetProperty("recipient").GetString()));
        Assert.Null((await Vnti.Contracts.Federation.SignedDocument.VerifyAsync(statement.GetProperty("signed").GetString()!, Vnti.Contracts.Federation.SignedDocument.PlatformStatementType, "node:TT", registry.KeysFor("node:TT"), TimeProvider.System)).Payload);
    }
}
