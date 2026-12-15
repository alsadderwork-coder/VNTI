using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// Governance features of the pilot end to end: reconsideration by another supervisor (FR-APP-014),
/// cross-country data requests decided by the source country (FR-FED-003..006), dual control of
/// product publication (FR-AUD-010), the operations report (FR-ADM-003/004) and data subject
/// requests (FR-AUD-007, FR-ID-013). Synthetic data only.
/// </summary>
public sealed class PilotGovernanceTests(PostgresFixture postgres)
{
    private static readonly string[] NotAScope = ["bank-statements"];
    private static readonly string[] HistoryScopes = ["application-history", "decision-history"];
    private static readonly string[] NotRequested = ["authorisation-status"];
    private static readonly string[] ApplicationHistory = ["application-history"];

    [Fact]
    public async Task Refusal_is_reconsidered_and_another_country_answers_only_the_scope_it_allows()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var hub = stack.Client("hub");
        var sim = stack.Client("simulators");
        await PilotStack.WaitForAsync(() => hub.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");

        // A traveller whose screening needs an officer in both countries.
        var email = $"gov-{Guid.NewGuid():N}@example.test";
        PilotStack.UseToken(hub, await RegisterAndSignInAsync(hub, sim, email, ct));
        (await hub.PutAsJsonAsync("/api/traveller/profile/personal", new { declaresLatestVisit = true, givenNames = "Rana", surname = "Watchlisted", dateOfBirth = "1988-07-21", nationality = "JOR" }, ct)).EnsureSuccessStatusCode();
        (await hub.PostAsJsonAsync("/api/traveller/profile/documents", new { documentType = "P", issuingCountry = "JOR", number = "GOV0000001", expiresOn = "2034-01-01" }, ct)).EnsureSuccessStatusCode();
        (await hub.PostAsJsonAsync("/api/traveller/profile/verify-identity", new { faceToken = $"face-{Guid.NewGuid():N}" }, ct)).EnsureSuccessStatusCode();
        var answers = new Dictionary<string, string> { ["purpose"] = "Business", ["arrivalDate"] = "2027-04-01", ["stayDays"] = "7", ["funds"] = "4000" };
        (await hub.PostAsJsonAsync("/api/traveller/submissions", new
        {
            consentGiven = true,
            items = new[]
            {
                new { destination = "SA", productCode = "SA-VISIT-MULTI", expedited = false, answers },
                new { destination = "AE", productCode = "AE-VISIT-30", expedited = false, answers },
            },
        }, ct)).EnsureSuccessStatusCode();
        var drafts = await WaitForDraftsAsync(hub, d => d.Count == 2 && d.All(x => x.GetProperty("status").GetString() == "PaymentRequired"), "payment required", ct);
        foreach (var draft in drafts)
        {
            var checkoutId = draft.GetProperty("checkoutUrl").GetString()!.Split('/').Last();
            (await sim.PostAsync($"/payments/v1/checkouts/{checkoutId}/complete?outcome=paid", null, ct)).EnsureSuccessStatusCode();
        }

        // SA officer refuses.
        var saOfficer = await SignedInAsync(stack, "SA", "officer@sa.vnti.test");
        var saQueue = await PilotStack.WaitForAsync(() => saOfficer.GetFromJsonAsync<JsonElement>("/api/countries/SA/applications?status=UnderReview", ct), q => q.GetArrayLength() == 1, "SA queue");
        var saCase = saQueue[0].GetProperty("id").GetGuid();
        (await saOfficer.PostAsync($"/api/countries/SA/applications/{saCase}/claim", null, ct)).EnsureSuccessStatusCode();
        (await saOfficer.PostAsJsonAsync($"/api/countries/SA/applications/{saCase}/decision", new { outcome = "Refuse", reasonCode = "insufficient-evidence", reasonText = "Purpose of travel not supported." }, ct)).EnsureSuccessStatusCode();
        drafts = await WaitForDraftsAsync(hub, d => Status(d, "SA") == "Refused", "SA refused", ct);

        // The traveller asks for reconsideration; a supervisor grants it on reconsideration.
        var saDraft = drafts.Single(d => d.GetProperty("destination").GetString() == "SA").GetProperty("id").GetGuid();
        (await hub.PostAsJsonAsync($"/api/traveller/applications/{saDraft}/reconsideration", new { grounds = "Invitation letter from the trade fair attached to my answers." }, ct)).EnsureSuccessStatusCode();
        await WaitForDraftsAsync(hub, d => Status(d, "SA") == "UnderReconsideration", "SA under reconsideration", ct);
        var second = await hub.PostAsJsonAsync($"/api/traveller/applications/{saDraft}/reconsideration", new { grounds = "Again." }, ct);
        Assert.False(second.IsSuccessStatusCode);

        var saSupervisor = await SignedInAsync(stack, "SA", "supervisor@sa.vnti.test");
        (await saSupervisor.PostAsync($"/api/countries/SA/applications/{saCase}/claim", null, ct)).EnsureSuccessStatusCode();
        (await saSupervisor.PostAsJsonAsync($"/api/countries/SA/applications/{saCase}/decision", new { outcome = "Grant", reasonCode = "criteria-met", reasonText = "Grounds accepted on reconsideration." }, ct)).EnsureSuccessStatusCode();
        await WaitForDraftsAsync(hub, d => Status(d, "SA") == "Granted", "SA granted on reconsideration", ct);
        var saDetail = await saSupervisor.GetFromJsonAsync<JsonElement>($"/api/countries/SA/applications/{saCase}", ct);
        Assert.Equal("Reconsideration", saDetail.GetProperty("decision").GetProperty("stage").GetString());

        // AE officer asks SA for the applicant's application and decision history.
        var aeOfficer = await SignedInAsync(stack, "AE", "officer@ae.vnti.test");
        var aeQueue = await PilotStack.WaitForAsync(() => aeOfficer.GetFromJsonAsync<JsonElement>("/api/countries/AE/applications?status=UnderReview", ct), q => q.GetArrayLength() == 1, "AE queue");
        var aeCase = aeQueue[0].GetProperty("id").GetGuid();
        var invalid = await aeOfficer.PostAsJsonAsync($"/api/countries/AE/applications/{aeCase}/cross-border-requests", new { sourceCountry = "SA", purpose = "Assess travel history", legalBasis = "Bilateral agreement", scope = NotAScope }, ct);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        (await aeOfficer.PostAsJsonAsync($"/api/countries/AE/applications/{aeCase}/cross-border-requests", new
        {
            sourceCountry = "SA",
            purpose = "Assess the applicant's travel history for this application",
            legalBasis = "AE-SA data exchange arrangement, article 4 (synthetic)",
            scope = HistoryScopes,
        }, ct)).EnsureSuccessStatusCode();

        // SA's supervisor sees the request and releases application history only.
        var incoming = await PilotStack.WaitForAsync(() => saSupervisor.GetFromJsonAsync<JsonElement>("/api/countries/SA/cross-border-requests/incoming", ct), r => r.GetArrayLength() == 1, "SA incoming request");
        var request = incoming[0];
        Assert.Equal("AE", request.GetProperty("counterpartCountry").GetString());
        Assert.Equal(1, request.GetProperty("availableRecords").GetProperty("application-history").GetInt32());
        Assert.Equal(2, request.GetProperty("availableRecords").GetProperty("decision-history").GetInt32());
        var tooMuch = await saSupervisor.PostAsJsonAsync($"/api/countries/SA/cross-border-requests/{request.GetProperty("id").GetGuid()}/decide", new { release = true, scope = NotRequested, note = "x" }, ct);
        Assert.Equal(HttpStatusCode.BadRequest, tooMuch.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await saOfficer.GetAsync("/api/countries/SA/cross-border-requests/incoming", ct)).StatusCode);
        (await saSupervisor.PostAsJsonAsync($"/api/countries/SA/cross-border-requests/{request.GetProperty("id").GetGuid()}/decide", new
        {
            release = true,
            scope = ApplicationHistory,
            note = "Application history only; decision reasons stay with SA.",
        }, ct)).EnsureSuccessStatusCode();

        // AE receives a verified answer with only the released scope.
        var answered = await PilotStack.WaitForAsync(
            () => aeOfficer.GetFromJsonAsync<JsonElement>($"/api/countries/AE/applications/{aeCase}/cross-border-requests", ct),
            r => r.GetArrayLength() == 1 && r[0].GetProperty("status").GetString() != "Pending",
            "AE answer");
        var answer = answered[0];
        Assert.Equal("Released", answer.GetProperty("status").GetString());
        Assert.Equal(["application-history"], answer.GetProperty("releasedScope").EnumerateArray().Select(s => s.GetString()).ToArray());
        var data = answer.GetProperty("data");
        Assert.Equal("Granted", data.GetProperty("applications")[0].GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, data.GetProperty("decisions").ValueKind);

        // The traveller's export lists the request, without the released data.
        var export = await hub.GetFromJsonAsync<JsonElement>("/api/traveller/data-export", ct);
        var routed = export.GetProperty("crossBorderRequests");
        Assert.Equal(1, routed.GetArrayLength());
        Assert.Equal("Released", routed[0].GetProperty("outcome").GetString());

        // Operations report for the period.
        var report = await saSupervisor.GetFromJsonAsync<JsonElement>("/api/countries/SA/reports/operations", ct);
        Assert.Equal(JsonValueKind.Object, report.ValueKind);

        // Audit chains stay intact on both sides.
        Assert.True((await saSupervisor.GetFromJsonAsync<JsonElement>("/api/countries/SA/audit/verify", ct)).GetProperty("isIntact").GetBoolean());
        var aeSupervisor = await SignedInAsync(stack, "AE", "supervisor@ae.vnti.test");
        Assert.True((await aeSupervisor.GetFromJsonAsync<JsonElement>("/api/countries/AE/audit/verify", ct)).GetProperty("isIntact").GetBoolean());
    }

    [Fact]
    public async Task Publication_needs_a_second_supervisor_and_profile_corrections_need_a_reviewer()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var hub = stack.Client("hub");
        var sim = stack.Client("simulators");
        await PilotStack.WaitForAsync(() => hub.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");

        // Dual control: the supervisor who submits a version cannot approve it.
        var first = await SignedInAsync(stack, "AE", "supervisor@ae.vnti.test");
        var products = await first.GetFromJsonAsync<JsonElement>("/api/countries/AE/products", ct);
        var current = products.EnumerateArray().First(p => p.GetProperty("status").GetString() == "Published");
        var definition = JsonDocument.Parse(current.GetProperty("definitionJson").GetString()!).RootElement;
        var draft = await (await first.PostAsJsonAsync("/api/countries/AE/products", new { productCode = current.GetProperty("productCode").GetString(), name = "AE visit (revised)", definition }, ct)).Content.ReadFromJsonAsync<JsonElement>(ct);
        var draftId = draft.GetProperty("id").GetGuid();
        (await first.PostAsync($"/api/countries/AE/products/{draftId}/publish", null, ct)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await first.PostAsync($"/api/countries/AE/products/{draftId}/approve", null, ct)).StatusCode);
        var secondSupervisor = await SignedInAsync(stack, "AE", "supervisor2@ae.vnti.test");
        var approved = await (await secondSupervisor.PostAsync($"/api/countries/AE/products/{draftId}/approve", null, ct)).Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.Equal("Published", approved.GetProperty("status").GetString());
        await PilotStack.WaitForAsync(() => hub.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.EnumerateArray().Any(p => p.GetProperty("name").GetString() == "AE visit (revised)"), "revised product in catalogue");

        // Profile correction: proposed by the traveller, applied only after a reviewer approves.
        PilotStack.UseToken(hub, await RegisterAndSignInAsync(hub, sim, $"fix-{Guid.NewGuid():N}@example.test", ct));
        (await hub.PutAsJsonAsync("/api/traveller/profile/personal", new { declaresLatestVisit = true, givenNames = "Hadi", surname = "Typo", dateOfBirth = "1992-02-02", nationality = "JOR" }, ct)).EnsureSuccessStatusCode();
        (await hub.PostAsJsonAsync("/api/traveller/profile/documents", new { documentType = "P", issuingCountry = "JOR", number = "FIX0000001", expiresOn = "2034-01-01" }, ct)).EnsureSuccessStatusCode();
        (await hub.PostAsJsonAsync("/api/traveller/profile/verify-identity", new { faceToken = $"face-{Guid.NewGuid():N}" }, ct)).EnsureSuccessStatusCode();
        (await hub.PostAsJsonAsync("/api/traveller/data-requests", new
        {
            kind = "Correction",
            reason = "My surname is misspelt.",
            proposed = new { givenNames = "Hadi", surname = "Typed", dateOfBirth = "1992-02-02", nationality = "JOR" },
        }, ct)).EnsureSuccessStatusCode();
        Assert.Equal("TYPO", (await hub.GetFromJsonAsync<JsonElement>("/api/traveller/profile", ct)).GetProperty("personal").GetProperty("surname").GetString());

        var reviewer = stack.Client("hub");
        PilotStack.UseToken(reviewer, await PilotStack.SignInAsync(reviewer, "/auth/v1/platform/login", "reviewer@platform.vnti.test", PilotStack.Password));
        var open = await reviewer.GetFromJsonAsync<JsonElement>("/api/platform/data-requests", ct);
        var correction = open.EnumerateArray().Single(r => r.GetProperty("reason").GetString() == "My surname is misspelt.");
        Assert.Equal("TYPO", correction.GetProperty("current").GetProperty("surname").GetString());
        (await reviewer.PostAsJsonAsync($"/api/platform/data-requests/{correction.GetProperty("id").GetGuid()}/decide", new { approve = true, note = "Matches the passport data page." }, ct)).EnsureSuccessStatusCode();
        Assert.Equal("TYPED", (await hub.GetFromJsonAsync<JsonElement>("/api/traveller/profile", ct)).GetProperty("personal").GetProperty("surname").GetString());

        var mine = await hub.GetFromJsonAsync<JsonElement>("/api/traveller/data-requests", ct);
        Assert.Equal("Approved", mine[0].GetProperty("status").GetString());
    }

    private static async Task<HttpClient> SignedInAsync(PilotStack stack, string node, string email)
    {
        var client = stack.Client(node);
        PilotStack.UseToken(client, await PilotStack.SignInAsync(client, "/auth/v1/login", email, PilotStack.Password));
        return client;
    }

    private static async Task<string> RegisterAndSignInAsync(HttpClient hub, HttpClient sim, string email, CancellationToken ct)
    {
        (await hub.PostAsJsonAsync("/auth/v1/register", new { email, password = PilotStack.Password, displayName = "Synthetic traveller" }, ct)).EnsureSuccessStatusCode();
        var mail = await PilotStack.WaitForAsync(() => sim.GetFromJsonAsync<JsonElement>($"/notifications/v1/messages?to={Uri.EscapeDataString(email)}", ct), m => m.GetArrayLength() > 0, "verification e-mail");
        var code = mail[0].GetProperty("body").GetString()!.Split(' ').First(w => w.Length == 7 && w.EndsWith('.')).TrimEnd('.');
        (await hub.PostAsJsonAsync("/auth/v1/verify-email", new { email, code }, ct)).EnsureSuccessStatusCode();
        return await PilotStack.SignInAsync(hub, "/auth/v1/login", email, PilotStack.Password);
    }

    private static Task<List<JsonElement>> WaitForDraftsAsync(HttpClient hub, Func<List<JsonElement>, bool> done, string what, CancellationToken ct) =>
        PilotStack.WaitForAsync(async () => (await hub.GetFromJsonAsync<JsonElement>("/api/traveller/applications", ct)).EnumerateArray().ToList(), d => d.Count > 0 && done(d), what);

    private static string? Status(List<JsonElement> drafts, string destination) =>
        drafts.FirstOrDefault(d => d.GetProperty("destination").GetString() == destination) is { ValueKind: JsonValueKind.Object } draft ? draft.GetProperty("status").GetString() : null;
}
