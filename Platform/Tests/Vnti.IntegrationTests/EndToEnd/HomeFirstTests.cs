using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Vnti.Api.Common;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// ADR-049 with the country packs: JM publishes a home approval and takes one payment for every country (single
/// payment); TT runs its own workflow for Jamaican citizens. A Jamaican citizen is approved at home first, pays once,
/// TT receives the application already paid, and the card is released only when every country has decided. When
/// the home country refuses, TT never receives the application and the share collected for TT is refunded.
/// </summary>
public sealed class HomeFirstTests(PostgresFixture postgres)
{
    private static readonly Dictionary<string, string> Answers = new();

    private static Task<PilotStack> StartAsync(PostgresFixture postgres) =>
        PilotStack.StartAsync(postgres, (country, builder) =>
        {
            builder.UseSetting("Seed:CountryPack", "true");
            builder.UseSetting("Workflow:Connections:national-register:BaseUrl", $"http://simulators/national/v1/{country}/");
            builder.UseSetting("Workflow:AllowedHosts:0", "simulators");
        });

    [Fact]
    public async Task A_citizen_is_approved_at_home_first_pays_once_and_the_card_waits_for_every_country()
    {
        await using var stack = await StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var home = stack.Client("home");
        var sim = stack.Client("simulators");
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue with one service per country (ADR-053)");

        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, sim, $"home-first-{Guid.NewGuid():N}@example.test", ct));
        await TravellerFlow.ActivateProfileAsync(home, "Keisha", $"Home{Guid.NewGuid():N}"[..12], $"HF{Random.Shared.Next(1000000, 9999999)}", ct, nationality: "JAM");

        var preview = await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/api/traveller/submissions/first-approval", ct), p => p.GetProperty("kind").GetString() == "home" && p.GetProperty("paymentMode").GetString() == "single", "home approval preview");
        Assert.Equal("JM-HOME-APPROVAL", preview.GetProperty("productCode").GetString());
        Assert.Equal("single", preview.GetProperty("paymentMode").GetString());

        (await home.PostAsJsonAsync("/api/traveller/submissions", new
        {
            consentGiven = true,
            items = new[] { new { destination = "TT", productCode = "TT-PRECLEARANCE", expedited = false, answers = Answers } },
        }, ct)).EnsureSuccessStatusCode();

        // One payment, to JM, that includes TT's fee converted at JM's published rate; TT waits.
        var drafts = await DraftsAsync(home, d => StatusOf(d, "HomeApproval") == "PaymentRequired", "home approval asks for payment", ct);
        Assert.Equal("WaitingForApproval", StatusOf(drafts, "Destination"));
        var gate = drafts.Single(d => d.GetProperty("role").GetString() == "HomeApproval");
        Assert.Contains(gate.GetProperty("quote").GetProperty("lines").EnumerateArray(), l => l.GetProperty("code").GetString() == "member-TT");
        Assert.Equal("JMD", gate.GetProperty("quote").GetProperty("currency").GetString());
        (await sim.PostAsync($"/payments/v1/checkouts/{gate.GetProperty("checkoutUrl").GetString()!.Split('/').Last()}/complete?outcome=paid", null, ct)).EnsureSuccessStatusCode();

        // JM decides (an officer if its rules send the case to review), then TT receives the application already paid.
        await DecideAsync(stack, home, "JM", "HomeApproval", grant: true, ct);
        drafts = await DraftsAsync(home, d => StatusOf(d, "Destination") is "InAssessment" or "UnderReview" or "Granted", "TT received, already paid", ct);
        var tt = drafts.Single(d => d.GetProperty("role").GetString() == "Destination");
        Assert.True(tt.GetProperty("prepaid").GetBoolean());

        // The card is held while TT has not decided.
        var submission = await SubmissionAsync(home, ct);
        Assert.Equal(JsonValueKind.Null, submission.GetProperty("cardReleasedAt").ValueKind);

        // TT ran its workflow for Jamaican citizens, with its own risk level on the case.
        var ttOfficer = await TravellerFlow.SignedInAsync(stack, "TT", "officer@tt.vnti.test");
        var ttCases = await PilotStack.WaitForAsync(() => ttOfficer.GetFromJsonAsync<JsonElement>("/api/countries/TT/applications", ct), q => q.GetArrayLength() == 1, "TT case");
        var ttDetail = await PilotStack.WaitForAsync(
            () => ttOfficer.GetFromJsonAsync<JsonElement>($"/api/countries/TT/applications/{ttCases[0].GetProperty("id").GetGuid()}", ct),
            // The intake assessment (country default matrix) shows until the workflow's risk step is visible on the case.
            d => d.GetProperty("workflowLog").EnumerateArray().Any(s => s.GetProperty("stepId").GetString() == "risk")
                && d.GetProperty("risk").ValueKind == JsonValueKind.Object
                && d.GetProperty("risk").GetProperty("matrix").GetString() != "DEFAULT",
            "TT ran the Jamaican citizens workflow and its CARICOM risk step");
        Assert.Equal(JsonValueKind.Object, ttDetail.GetProperty("risk").ValueKind);
        // ADR-069: the Jamaican citizens workflow names TT's CARICOM matrix, pinned at version 1 when the seed published it.
        Assert.Equal("CARICOM v1", ttDetail.GetProperty("risk").GetProperty("matrix").GetString());
        Assert.Equal("destination", ttDetail.GetProperty("submission").GetProperty("stage").GetString());
        Assert.Equal("JM", ttDetail.GetProperty("submission").GetProperty("paidTo").GetString());

        // OP item 25: TT's service uses the first approval, so the package says JM, the home country, approved it first.
        var firstApproved = ttDetail.GetProperty("package").GetProperty("firstApprovedBy");
        Assert.Equal("JM", firstApproved.GetProperty("country").GetString());
        Assert.Equal("home", firstApproved.GetProperty("kind").GetString());

        await DecideAsync(stack, home, "TT", "Destination", grant: true, ct);
        submission = await PilotStack.WaitForAsync(() => SubmissionAsync(home, ct), s => s.GetProperty("cardReleasedAt").ValueKind != JsonValueKind.Null, "card released after every country decided");
        Assert.Equal("Completed", submission.GetProperty("status").GetString());
    }

    [Fact]
    public async Task A_home_refusal_stops_the_others_and_refunds_their_share()
    {
        await using var stack = await StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var home = stack.Client("home");
        var sim = stack.Client("simulators");
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue with one service per country (ADR-053)");

        // On the national watchlist: JM's home approval goes to an officer.
        var surname = $"Held{Guid.NewGuid():N}"[..12];
        (await sim.PostAsJsonAsync("/screening/v1/watchlist", new { surname }, ct)).EnsureSuccessStatusCode();
        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, sim, $"home-refused-{Guid.NewGuid():N}@example.test", ct));
        await TravellerFlow.ActivateProfileAsync(home, "Andre", surname, $"HR{Random.Shared.Next(1000000, 9999999)}", ct, nationality: "JAM");
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/api/traveller/submissions/first-approval", ct), p => p.GetProperty("kind").GetString() == "home", "home approval published by the pack");
        (await home.PostAsJsonAsync("/api/traveller/submissions", new
        {
            consentGiven = true,
            items = new[] { new { destination = "TT", productCode = "TT-PRECLEARANCE", expedited = false, answers = Answers } },
        }, ct)).EnsureSuccessStatusCode();
        await TravellerFlow.PayInOrderAsync(home, sim, 1, ct);

        await DecideAsync(stack, home, "JM", "HomeApproval", grant: false, ct);
        var drafts = await DraftsAsync(home, d => StatusOf(d, "Destination") == "NotForwarded", "TT not sent", ct);
        Assert.False(drafts.Single(d => d.GetProperty("role").GetString() == "Destination").GetProperty("prepaid").GetBoolean());

        // The node's job refunds the share it collected for TT; the JM fee itself is kept.
        await stack.Nodes["JM"].Services.GetRequiredService<NodeJobsWorker>().RunOnceAsync(ct);
        var jmOfficer = await TravellerFlow.SignedInAsync(stack, "JM", "officer@jm.vnti.test");
        var jmCase = (await jmOfficer.GetFromJsonAsync<JsonElement>("/api/countries/JM/applications", ct))[0].GetProperty("id").GetGuid();
        var detail = await jmOfficer.GetFromJsonAsync<JsonElement>($"/api/countries/JM/applications/{jmCase}", ct);
        Assert.True(detail.GetProperty("submission").GetProperty("collectedShareRefunded").GetBoolean());
        var submission = await SubmissionAsync(home, ct);
        Assert.Equal(JsonValueKind.Null, submission.GetProperty("cardReleasedAt").ValueKind);
    }

    /// <summary>Grants or refuses the application of one role, through an officer when the country's rules sent it to review.</summary>
    private static async Task DecideAsync(PilotStack stack, HttpClient home, string country, string role, bool grant, CancellationToken ct)
    {
        // The traveller sees "in assessment" until a decision; the node's case says whether an officer has it.
        var officer = await TravellerFlow.SignedInAsync(stack, country, $"officer@{country.ToLowerInvariant()}.vnti.test");
        var cases = await PilotStack.WaitForAsync(
            () => officer.GetFromJsonAsync<JsonElement>($"/api/countries/{country}/applications", ct),
            q => q.EnumerateArray().Any(c => c.GetProperty("status").GetString() is "UnderReview" or "Granted"),
            $"{country} case in review or granted");
        var current = cases.EnumerateArray().First(c => c.GetProperty("status").GetString() is "UnderReview" or "Granted");
        if (current.GetProperty("status").GetString() == "Granted")
        {
            Assert.True(grant, $"{country} granted automatically; the test needed a review");
        }
        else
        {
            var caseId = current.GetProperty("id").GetGuid();
            (await officer.PostAsync($"/api/countries/{country}/applications/{caseId}/claim", null, ct)).EnsureSuccessStatusCode();
            (await officer.PostAsJsonAsync($"/api/countries/{country}/applications/{caseId}/decision",
                grant
                    ? new { outcome = "Grant", reasonCode = "criteria-met", reasonText = (string?)"Checked by the officer." }
                    : new { outcome = "Refuse", reasonCode = "documents-insufficient", reasonText = (string?)"Watchlist match confirmed." }, ct)).EnsureSuccessStatusCode();
        }

        await DraftsAsync(home, d => StatusOf(d, role) == (grant ? "Granted" : "Refused"), $"{country} {role} {(grant ? "granted" : "refused")}", ct);
    }

    private static Task<List<JsonElement>> DraftsAsync(HttpClient home, Func<List<JsonElement>, bool> until, string what, CancellationToken ct) =>
        PilotStack.WaitForAsync(async () => (await home.GetFromJsonAsync<JsonElement>("/api/traveller/applications", ct)).EnumerateArray().ToList(), until, what);

    private static async Task<JsonElement> SubmissionAsync(HttpClient home, CancellationToken ct) =>
        (await home.GetFromJsonAsync<JsonElement>("/api/traveller/submissions", ct)).EnumerateArray().Single();

    private static string? StatusOf(List<JsonElement> drafts, string role) =>
        drafts.SingleOrDefault(d => d.GetProperty("role").GetString() == role) is { ValueKind: JsonValueKind.Object } d ? d.GetProperty("status").GetString() : null;
}
