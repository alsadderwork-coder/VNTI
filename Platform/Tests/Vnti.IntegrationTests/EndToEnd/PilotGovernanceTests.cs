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
        var home = stack.Client("home");
        var sim = stack.Client("simulators");
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");

        // A traveller whose screening needs an officer in both countries.
        var email = $"gov-{Guid.NewGuid():N}@example.test";
        PilotStack.UseToken(home, await RegisterAndSignInAsync(home, sim, email, ct));
        (await home.PutAsJsonAsync("/api/traveller/profile/personal", new { declaresLatestVisit = true, givenNames = "Rana", surname = "Watchlisted", dateOfBirth = "1988-07-21", nationality = "JOR" }, ct)).EnsureSuccessStatusCode();
        (await home.PostAsJsonAsync("/api/traveller/profile/documents", new { documentType = "P", issuingCountry = "JOR", number = "GOV0000001", expiresOn = "2034-01-01" }, ct)).EnsureSuccessStatusCode();
        (await home.PostAsJsonAsync("/api/traveller/profile/verify-identity", new { faceToken = $"face-{Guid.NewGuid():N}" }, ct)).EnsureSuccessStatusCode();
        var answers = new Dictionary<string, string>();
        (await home.PostAsJsonAsync("/api/traveller/submissions", new
        {
            consentGiven = true,
            items = new[]
            {
                new { destination = "JM", productCode = "JM-PRECLEARANCE", expedited = false, answers, primary = true },
                new { destination = "TT", productCode = "TT-PRECLEARANCE", expedited = false, answers, primary = false },
            },
        }, ct)).EnsureSuccessStatusCode();
        // ADR-049: JM, the primary country, decides first; TT waits for JM's approval. ADR-074: JM's pre-clearance is free.
        List<JsonElement> drafts;

        // JM officer refuses.
        var jmOfficer = await SignedInAsync(stack, "JM", "officer@jm.vnti.test");
        var jmQueue = await PilotStack.WaitForAsync(() => jmOfficer.GetFromJsonAsync<JsonElement>("/api/countries/JM/applications?status=UnderReview", ct), q => q.GetArrayLength() == 1, "JM queue");
        var jmCase = jmQueue[0].GetProperty("id").GetGuid();
        (await jmOfficer.PostAsync($"/api/countries/JM/applications/{jmCase}/claim", null, ct)).EnsureSuccessStatusCode();
        // ADR-063 (walkthrough item 13): the reason comes from the country's list for the outcome.
        var unknownReason = await jmOfficer.PostAsJsonAsync($"/api/countries/JM/applications/{jmCase}/decision", new { outcome = "Refuse", reasonCode = "criteria-met", reasonText = "x" }, ct);
        Assert.Equal(HttpStatusCode.BadRequest, unknownReason.StatusCode);
        await jmOfficer.PostAsync($"/api/countries/JM/applications/{jmCase}/claim", null, ct); // OP item 6: claim before acting
        (await jmOfficer.PostAsJsonAsync($"/api/countries/JM/applications/{jmCase}/decision", new { outcome = "Refuse", reasonCode = "documents-insufficient", reasonText = "Purpose of travel not supported.", travellerNote = "Please add an invitation letter." }, ct)).EnsureSuccessStatusCode();
        drafts = await WaitForDraftsAsync(home, d => Status(d, "JM") == "Refused" && Status(d, "TT") == "NotForwarded", "JM refused, TT not sent", ct);
        // The traveller reads the reason's label and the note; the internal note never leaves JM.
        var refusedView = drafts.Single(d => d.GetProperty("destination").GetString() == "JM");
        Assert.Equal("documents-insufficient", refusedView.GetProperty("decisionReason").GetString());
        Assert.Equal("Documents were missing or not sufficient", refusedView.GetProperty("decisionReasonLabel").GetProperty("en").GetString());
        Assert.Equal("Please add an invitation letter.", refusedView.GetProperty("decisionNote").GetString());
        Assert.DoesNotContain("Purpose of travel not supported", refusedView.GetRawText());

        // The traveller asks for reconsideration; a supervisor grants it on reconsideration.
        var jmDraft = drafts.Single(d => d.GetProperty("destination").GetString() == "JM").GetProperty("id").GetGuid();
        (await home.PostAsJsonAsync($"/api/traveller/applications/{jmDraft}/reconsideration", new { grounds = "Invitation letter from the trade fair attached to my answers." }, ct)).EnsureSuccessStatusCode();
        await WaitForDraftsAsync(home, d => Status(d, "JM") == "UnderReconsideration", "JM under reconsideration", ct);
        var second = await home.PostAsJsonAsync($"/api/traveller/applications/{jmDraft}/reconsideration", new { grounds = "Again." }, ct);
        Assert.False(second.IsSuccessStatusCode);

        var jmSupervisor = await SignedInAsync(stack, "JM", "supervisor@jm.vnti.test");
        (await jmSupervisor.PostAsync($"/api/countries/JM/applications/{jmCase}/claim", null, ct)).EnsureSuccessStatusCode();
        (await jmSupervisor.PostAsJsonAsync($"/api/countries/JM/applications/{jmCase}/decision", new { outcome = "Grant", reasonCode = "criteria-met", reasonText = "Grounds accepted on reconsideration." }, ct)).EnsureSuccessStatusCode();
        drafts = await WaitForDraftsAsync(home, d => Status(d, "JM") == "Granted", "JM granted on reconsideration", ct);
        // ADR-089: the reason of an approval is not given, and the refusal's reason is gone with it.
        var grantedView = drafts.Single(d => d.GetProperty("destination").GetString() == "JM");
        Assert.Equal((JsonValueKind.Null, JsonValueKind.Null), (grantedView.GetProperty("decisionReason").ValueKind, grantedView.GetProperty("decisionReasonLabel").ValueKind));
        // Granted on reconsideration: TT now receives the application (ADR-074 as amended: no payment at application).
        var jmDetail = await jmSupervisor.GetFromJsonAsync<JsonElement>($"/api/countries/JM/applications/{jmCase}", ct);
        Assert.Equal("Reconsideration", jmDetail.GetProperty("decision").GetProperty("stage").GetString());

        // TT officer asks JM directly (OP items 17-19): the application by number, a legal basis from TT's list, the person
        // matched at JM by passport, issuing country and date of birth.
        var ttOfficer = await SignedInAsync(stack, "TT", "officer@tt.vnti.test");
        var ttQueue = await PilotStack.WaitForAsync(() => ttOfficer.GetFromJsonAsync<JsonElement>("/api/countries/TT/applications?status=UnderReview", ct), q => q.GetArrayLength() == 1, "TT queue");
        var ttCase = ttQueue[0].GetProperty("id").GetGuid();
        var ttNumber = ttQueue[0].GetProperty("applicationNumber").GetString();
        var options = await ttOfficer.GetFromJsonAsync<JsonElement>("/api/countries/TT/cross-border-requests/options", ct);
        Assert.Equal(["JM"], options.GetProperty("members").EnumerateArray().Select(m => m.GetString()).ToArray());
        Assert.Contains(options.GetProperty("legalBases").EnumerateArray(), b => b.GetProperty("code").GetString() == "immigration-cooperation");
        var invalid = await ttOfficer.PostAsJsonAsync("/api/countries/TT/cross-border-requests", new { applicationNumber = ttNumber, providerCountry = "JM", purpose = "Assess travel history", legalBasisCode = "border-security", scope = NotAScope }, ct);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        var unknownBasis = await ttOfficer.PostAsJsonAsync("/api/countries/TT/cross-border-requests", new { applicationNumber = ttNumber, providerCountry = "JM", purpose = "Assess travel history", legalBasisCode = "made-up", scope = HistoryScopes }, ct);
        Assert.Equal(HttpStatusCode.BadRequest, unknownBasis.StatusCode);
        var sent = await ttOfficer.PostAsJsonAsync("/api/countries/TT/cross-border-requests", new
        {
            applicationNumber = ttNumber,
            providerCountry = "JM",
            purpose = "Assess the applicant's travel history for this application",
            legalBasisCode = "immigration-cooperation",
            scope = HistoryScopes,
            extraRequested = "Any note on the invitation letter (synthetic).",
        }, ct);
        Assert.True(sent.IsSuccessStatusCode, await sent.Content.ReadAsStringAsync(ct));

        // JM's supervisor sees the request (with its response target) and releases application history only.
        var incoming = await PilotStack.WaitForAsync(() => jmSupervisor.GetFromJsonAsync<JsonElement>("/api/countries/JM/cross-border-requests/incoming", ct), r => r.GetArrayLength() == 1, "JM incoming request");
        var request = incoming[0];
        Assert.Equal("TT", request.GetProperty("counterpartCountry").GetString());
        Assert.Equal("Any note on the invitation letter (synthetic).", request.GetProperty("extraRequested").GetString());
        Assert.NotEqual(JsonValueKind.Null, request.GetProperty("dueAt").ValueKind);
        Assert.False(request.GetProperty("overdue").GetBoolean());
        Assert.Equal(1, request.GetProperty("availableRecords").GetProperty("application-history").GetInt32());
        Assert.Equal(2, request.GetProperty("availableRecords").GetProperty("decision-history").GetInt32());
        var tooMuch = await jmSupervisor.PostAsJsonAsync($"/api/countries/JM/cross-border-requests/{request.GetProperty("id").GetGuid()}/decide", new { release = true, scope = NotRequested, note = "x" }, ct);
        Assert.Equal(HttpStatusCode.BadRequest, tooMuch.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await jmOfficer.GetAsync("/api/countries/JM/cross-border-requests/incoming", ct)).StatusCode);

        // O38: JM asks TT to clarify first; TT answers and the request is open again at JM with the exchange.
        var requestId = request.GetProperty("id").GetGuid();
        (await jmSupervisor.PostAsJsonAsync($"/api/countries/JM/cross-border-requests/{requestId}/clarification", new { text = "Which trip does the invitation letter cover?" }, ct)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await jmSupervisor.PostAsJsonAsync($"/api/countries/JM/cross-border-requests/{requestId}/decide", new { release = false, note = "x" }, ct)).StatusCode);
        var toClarify = await PilotStack.WaitForAsync(
            () => ttOfficer.GetFromJsonAsync<JsonElement>($"/api/countries/TT/cross-border-requests/outgoing?application={ttNumber}", ct),
            r => r.GetArrayLength() == 1 && r[0].GetProperty("status").GetString() == "ClarificationRequested", "TT asked to clarify");
        Assert.Equal("Which trip does the invitation letter cover?", toClarify[0].GetProperty("clarifications")[0].GetProperty("text").GetString());
        (await ttOfficer.PostAsJsonAsync($"/api/countries/TT/cross-border-requests/{toClarify[0].GetProperty("id").GetGuid()}/clarify", new { text = "The March business trip (synthetic)." }, ct)).EnsureSuccessStatusCode();
        await PilotStack.WaitForAsync(() => jmSupervisor.GetFromJsonAsync<JsonElement>("/api/countries/JM/cross-border-requests/incoming", ct),
            r => r.GetArrayLength() == 1 && r[0].GetProperty("status").GetString() == "Pending" && r[0].GetProperty("clarifications").GetArrayLength() == 2, "JM clarified request");

        (await jmSupervisor.PostAsJsonAsync($"/api/countries/JM/cross-border-requests/{request.GetProperty("id").GetGuid()}/decide", new
        {
            release = true,
            scope = ApplicationHistory,
            note = "Application history only; decision reasons stay with JM.",
            extraShared = "The letter was checked with the inviting company (synthetic).",
        }, ct)).EnsureSuccessStatusCode();

        // TT receives a verified answer with only the released scope, the extra information, and JM's response target.
        var answered = await PilotStack.WaitForAsync(
            () => ttOfficer.GetFromJsonAsync<JsonElement>($"/api/countries/TT/cross-border-requests/outgoing?application={ttNumber}", ct),
            r => r.GetArrayLength() == 1 && r[0].GetProperty("status").GetString() != "Pending",
            "TT answer");
        var answer = answered[0];
        Assert.Equal("Released", answer.GetProperty("status").GetString());
        Assert.Equal(["application-history"], answer.GetProperty("releasedScope").EnumerateArray().Select(s => s.GetString()).ToArray());
        Assert.Equal("The letter was checked with the inviting company (synthetic).", answer.GetProperty("extraShared").GetString());
        Assert.NotEqual(JsonValueKind.Null, answer.GetProperty("dueAt").ValueKind);
        var data = answer.GetProperty("data");
        Assert.Equal("Granted", data.GetProperty("applications")[0].GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, data.GetProperty("decisions").ValueKind);
        Assert.Single((await ttOfficer.GetFromJsonAsync<JsonElement>($"/api/countries/TT/applications/{ttCase}/cross-border-requests", ct)).EnumerateArray());

        // O38: a second request is withdrawn before JM answers; JM can no longer decide it, and an answered one cannot be withdrawn.
        Assert.Equal(HttpStatusCode.Conflict, (await ttOfficer.PostAsJsonAsync($"/api/countries/TT/cross-border-requests/{answer.GetProperty("id").GetGuid()}/withdraw", new { text = "No longer needed" }, ct)).StatusCode);
        var again = await (await ttOfficer.PostAsJsonAsync("/api/countries/TT/cross-border-requests", new
        {
            applicationNumber = ttNumber,
            providerCountry = "JM",
            purpose = "Assess the applicant's travel history again",
            legalBasisCode = "immigration-cooperation",
            scope = HistoryScopes,
        }, ct)).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>(ct);
        var jmSecond = await PilotStack.WaitForAsync(() => jmSupervisor.GetFromJsonAsync<JsonElement>("/api/countries/JM/cross-border-requests/incoming", ct), r => r.GetArrayLength() == 1, "JM second request");
        (await ttOfficer.PostAsJsonAsync($"/api/countries/TT/cross-border-requests/{again.GetProperty("id").GetGuid()}/withdraw", new { text = "Asked by mistake" }, ct)).EnsureSuccessStatusCode();
        await PilotStack.WaitForAsync(() => jmSupervisor.GetFromJsonAsync<JsonElement>("/api/countries/JM/cross-border-requests/incoming?status=Withdrawn", ct), r => r.GetArrayLength() == 1, "JM sees the withdrawal");
        Assert.Equal(HttpStatusCode.Conflict, (await jmSupervisor.PostAsJsonAsync($"/api/countries/JM/cross-border-requests/{jmSecond[0].GetProperty("id").GetGuid()}/decide", new { release = false, note = "x" }, ct)).StatusCode);

        // ADR-066: the hosting country never carried it, so the traveller's export lists no routed request.
        var export = await home.GetFromJsonAsync<JsonElement>("/api/traveller/data-export", ct);
        Assert.Equal(0, export.GetProperty("crossBorderRequests").GetArrayLength());

        // Operations report for the period.
        var report = await jmSupervisor.GetFromJsonAsync<JsonElement>("/api/countries/JM/reports/operations", ct);
        Assert.Equal(JsonValueKind.Object, report.ValueKind);

        // Audit chains stay intact on both sides.
        Assert.True((await jmSupervisor.GetFromJsonAsync<JsonElement>("/api/countries/JM/audit/verify", ct)).GetProperty("isIntact").GetBoolean());
        var ttSupervisor = await SignedInAsync(stack, "TT", "supervisor@tt.vnti.test");
        Assert.True((await ttSupervisor.GetFromJsonAsync<JsonElement>("/api/countries/TT/audit/verify", ct)).GetProperty("isIntact").GetBoolean());
    }

    [Fact]
    public async Task Publication_needs_a_second_supervisor_and_profile_corrections_need_a_reviewer()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var home = stack.Client("home");
        var sim = stack.Client("simulators");
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");

        // Dual control: the supervisor who submits a version cannot approve it.
        var first = await SignedInAsync(stack, "TT", "supervisor@tt.vnti.test");
        var products = await first.GetFromJsonAsync<JsonElement>("/api/countries/TT/products", ct);
        var current = products.EnumerateArray().First(p => p.GetProperty("status").GetString() == "Published");
        var definition = JsonDocument.Parse(current.GetProperty("definitionJson").GetString()!).RootElement;
        var draft = await (await first.PostAsJsonAsync("/api/countries/TT/products", new { productCode = current.GetProperty("productCode").GetString(), name = "TT visit (revised)", definition }, ct)).Content.ReadFromJsonAsync<JsonElement>(ct);
        var draftId = draft.GetProperty("id").GetGuid();
        (await first.PostAsJsonAsync($"/api/countries/TT/products/{draftId}/publish", new { changeNote = "Integration test change" }, ct)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await first.PostAsync($"/api/countries/TT/products/{draftId}/approve", null, ct)).StatusCode);
        var secondSupervisor = await SignedInAsync(stack, "TT", "supervisor2@tt.vnti.test");
        var approved = await (await secondSupervisor.PostAsync($"/api/countries/TT/products/{draftId}/approve", null, ct)).Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.Equal("Published", approved.GetProperty("status").GetString());
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.EnumerateArray().Any(p => p.GetProperty("name").GetString() == "TT visit (revised)"), "revised product in catalogue");

        // Profile correction: proposed by the traveller, applied only after a reviewer approves.
        PilotStack.UseToken(home, await RegisterAndSignInAsync(home, sim, $"fix-{Guid.NewGuid():N}@example.test", ct));
        (await home.PutAsJsonAsync("/api/traveller/profile/personal", new { declaresLatestVisit = true, givenNames = "Hadi", surname = "Typo", dateOfBirth = "1992-02-02", nationality = "JOR" }, ct)).EnsureSuccessStatusCode();
        (await home.PostAsJsonAsync("/api/traveller/profile/documents", new { documentType = "P", issuingCountry = "JOR", number = "FIX0000001", expiresOn = "2034-01-01" }, ct)).EnsureSuccessStatusCode();
        (await home.PostAsJsonAsync("/api/traveller/profile/verify-identity", new { faceToken = $"face-{Guid.NewGuid():N}" }, ct)).EnsureSuccessStatusCode();
        (await home.PostAsJsonAsync("/api/traveller/data-requests", new
        {
            kind = "Correction",
            reason = "My surname is misspelt.",
            proposed = new { givenNames = "Hadi", surname = "Typed", dateOfBirth = "1992-02-02", nationality = "JOR" },
        }, ct)).EnsureSuccessStatusCode();
        Assert.Equal("TYPO", (await home.GetFromJsonAsync<JsonElement>("/api/traveller/profile", ct)).GetProperty("personal").GetProperty("surname").GetString());

        var reviewer = stack.Client("home");
        PilotStack.UseToken(reviewer, await PilotStack.SignInAsync(reviewer, "/auth/v1/platform/login", "reviewer@platform.vnti.test", PilotStack.Password));
        var open = await reviewer.GetFromJsonAsync<JsonElement>("/api/platform/data-requests", ct);
        var correction = open.EnumerateArray().Single(r => r.GetProperty("reason").GetString() == "My surname is misspelt.");
        Assert.Equal("TYPO", correction.GetProperty("current").GetProperty("surname").GetString());
        (await reviewer.PostAsJsonAsync($"/api/platform/data-requests/{correction.GetProperty("id").GetGuid()}/decide", new { approve = true, note = "Matches the passport data page." }, ct)).EnsureSuccessStatusCode();
        Assert.Equal("TYPED", (await home.GetFromJsonAsync<JsonElement>("/api/traveller/profile", ct)).GetProperty("personal").GetProperty("surname").GetString());

        var mine = await home.GetFromJsonAsync<JsonElement>("/api/traveller/data-requests", ct);
        Assert.Equal("Approved", mine[0].GetProperty("status").GetString());
    }

    private static async Task<HttpClient> SignedInAsync(PilotStack stack, string node, string email)
    {
        var client = stack.Client(node);
        PilotStack.UseToken(client, await PilotStack.SignInAsync(client, "/auth/v1/login", email, PilotStack.Password));
        return client;
    }

    private static async Task<string> RegisterAndSignInAsync(HttpClient home, HttpClient sim, string email, CancellationToken ct)
    {
        (await home.PostAsJsonAsync("/auth/v1/register", new { email, password = PilotStack.Password, displayName = "Synthetic traveller" }, ct)).EnsureSuccessStatusCode();
        var mail = await PilotStack.WaitForAsync(() => sim.GetFromJsonAsync<JsonElement>($"/notifications/v1/messages?to={Uri.EscapeDataString(email)}", ct), m => m.GetArrayLength() > 0, "verification e-mail");
        var code = mail[0].GetProperty("body").GetString()!.Split(' ').First(w => w.Length == 7 && w.EndsWith('.')).TrimEnd('.');
        (await home.PostAsJsonAsync("/auth/v1/verify-email", new { email, code }, ct)).EnsureSuccessStatusCode();
        return await PilotStack.SignInAsync(home, "/auth/v1/login", email, PilotStack.Password);
    }

    private static Task<List<JsonElement>> WaitForDraftsAsync(HttpClient home, Func<List<JsonElement>, bool> done, string what, CancellationToken ct) =>
        PilotStack.WaitForAsync(async () => (await home.GetFromJsonAsync<JsonElement>("/api/traveller/applications", ct)).EnumerateArray().ToList(), d => d.Count > 0 && done(d), what);

    private static string? Status(List<JsonElement> drafts, string destination) =>
        drafts.FirstOrDefault(d => d.GetProperty("destination").GetString() == destination) is { ValueKind: JsonValueKind.Object } draft ? draft.GetProperty("status").GetString() : null;
}
