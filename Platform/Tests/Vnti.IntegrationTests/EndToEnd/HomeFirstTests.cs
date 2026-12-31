using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// ADR-049 with the country packs, as ADR-073 changed it: JM publishes a home approval; TT runs its own workflow for
/// Jamaican citizens. A Jamaican citizen pays JM's fee and is approved at home first; TT then reviews without a fee
/// (ADR-074 as amended: destinations charge at trip time), and the card is released only when every country has decided. When the home country refuses,
/// TT never receives the application and never charges.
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
    public async Task A_citizen_is_approved_at_home_first_destinations_charge_nothing_and_the_card_waits_for_every_country()
    {
        await using var stack = await StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var home = stack.Client("home");
        var sim = stack.Client("simulators");
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue with one service per country (ADR-053)");

        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, sim, $"home-first-{Guid.NewGuid():N}@example.test", ct));
        await TravellerFlow.ActivateProfileAsync(home, "Keisha", $"Home{Guid.NewGuid():N}"[..12], $"HF{Random.Shared.Next(1000000, 9999999)}", ct, nationality: "JAM");

        var preview = await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/api/traveller/submissions/first-approval", ct), p => p.GetProperty("kind").GetString() == "home", "home approval preview");
        Assert.Equal("JM-HOME-APPROVAL", preview.GetProperty("productCode").GetString());

        // A double click on Submit makes one application: the second request is told that it exists.
        var clicks = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => home.PostAsJsonAsync("/api/traveller/submissions", new
        {
            consentGiven = true,
            items = new[] { new { destination = "TT", productCode = "TT-PRECLEARANCE", expedited = false, answers = Answers } },
        }, ct)));
        Assert.Single(clicks, r => r.IsSuccessStatusCode);
        Assert.Contains("application-open", await clicks.Single(r => !r.IsSuccessStatusCode).Content.ReadAsStringAsync(ct), StringComparison.Ordinal);

        // ADR-074: the one application fee goes to JM, the home country; TT waits for JM's approval.
        var drafts = await DraftsAsync(home, d => StatusOf(d, "HomeApproval") == "PaymentRequired", "home approval asks for the application fee", ct);
        Assert.Equal("WaitingForApproval", StatusOf(drafts, "Destination"));
        var gate = drafts.Single(d => d.GetProperty("role").GetString() == "HomeApproval");
        Assert.DoesNotContain(gate.GetProperty("quote").GetProperty("lines").EnumerateArray(), l => l.GetProperty("code").GetString()!.StartsWith("member-", StringComparison.Ordinal));
        Assert.Contains(gate.GetProperty("quote").GetProperty("lines").EnumerateArray(), l => l.GetProperty("code").GetString() == "application");
        (await sim.PostAsync($"/payments/v1/checkouts/{gate.GetProperty("checkoutUrl").GetString()!.Split('/').Last()}/complete?outcome=paid", null, ct)).EnsureSuccessStatusCode();

        // JM decides (an officer if its rules send the case to review); TT then reviews without asking for a fee
        // (ADR-074 as amended 22 December 2026: destinations charge only at trip time).
        await DecideAsync(stack, home, "JM", "HomeApproval", grant: true, ct);
        drafts = await DraftsAsync(home, d => StatusOf(d, "Destination") is "InAssessment" or "UnderReview" or "Granted", "TT reviews without a fee", ct);
        var tt = drafts.Single(d => d.GetProperty("role").GetString() == "Destination");
        Assert.Equal(JsonValueKind.Null, tt.GetProperty("checkoutUrl").ValueKind);
        Assert.Equal(0m, tt.GetProperty("quote").GetProperty("total").GetDecimal());

        // The card is held while TT has not decided. Both come from one answer: TT may grant between two requests.
        var submission = await SubmissionAsync(home, ct);
        if (StatusOf([.. submission.GetProperty("applications").EnumerateArray()], "Destination") != "Granted")
        {
            Assert.Equal(JsonValueKind.Null, submission.GetProperty("cardReleasedAt").ValueKind);
        }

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
        // ADR-090: the case keeps the matrix as it was; the level is the level of its cell.
        var risk = ttDetail.GetProperty("risk");
        var grid = risk.GetProperty("grid");
        var size = grid.GetProperty("size").GetInt32();
        Assert.Equal(size * size, grid.GetProperty("cells").GetArrayLength());
        Assert.Equal(risk.GetProperty("level").GetString(), grid.GetProperty("cells")[((risk.GetProperty("likelihood").GetInt32() - 1) * size) + risk.GetProperty("severity").GetInt32() - 1].GetString());
        // ADR-069: the Jamaican citizens workflow names TT's CARICOM matrix, pinned at version 1 when the seed published it.
        Assert.Equal("CARICOM v1", ttDetail.GetProperty("risk").GetProperty("matrix").GetString());
        // No share collected by another country, so the case shows no submission part.
        Assert.Equal(JsonValueKind.Null, ttDetail.GetProperty("submission").ValueKind);

        // OP item 25: TT's service uses the first approval, so the package says JM, the home country, approved it first.
        var firstApproved = ttDetail.GetProperty("package").GetProperty("firstApprovedBy");
        Assert.Equal("JM", firstApproved.GetProperty("country").GetString());
        Assert.Equal("home", firstApproved.GetProperty("kind").GetString());

        // ADR-095: TT's officer sees JM's risk level about its own citizen, and nothing of how JM reached it.
        var assessment = ttDetail.GetProperty("package").GetProperty("homeAssessment");
        Assert.Equal("JM", assessment.GetProperty("country").GetString());
        Assert.Equal("level", assessment.GetProperty("state").GetString());
        Assert.False(string.IsNullOrEmpty(assessment.GetProperty("level").GetString()));
        Assert.False(ttDetail.GetProperty("package").TryGetProperty("sealedHomeAssessment", out var closed) && closed.ValueKind != JsonValueKind.Null);

        // ADR-095: who may only see TT's own citizens does not find a foreign applicant.
        var ttAdmin = await TravellerFlow.SignedInAsync(stack, "TT", "admin@tt.vnti.test");
        var limited = (await ttAdmin.GetFromJsonAsync<JsonElement>("/api/countries/TT/users", ct)).EnumerateArray().First(u => u.GetProperty("email").GetString() == "supervisor2@tt.vnti.test").GetProperty("id").GetGuid();
        (await ttAdmin.PostAsJsonAsync($"/api/countries/TT/users/{limited}/exceptions", new { permission = "applications.read", grant = false, reason = "Works on own citizens only" }, ct)).EnsureSuccessStatusCode();
        var citizensOnly = await TravellerFlow.SignedInAsync(stack, "TT", "supervisor2@tt.vnti.test");
        Assert.Equal(0, (await citizensOnly.GetFromJsonAsync<JsonElement>("/api/countries/TT/applications", ct)).GetArrayLength());
        Assert.Equal(System.Net.HttpStatusCode.NotFound, (await citizensOnly.GetAsync($"/api/countries/TT/applications/{ttCases[0].GetProperty("id").GetGuid()}", ct)).StatusCode);

        await DecideAsync(stack, home, "TT", "Destination", grant: true, ct);
        submission = await PilotStack.WaitForAsync(() => SubmissionAsync(home, ct), s => s.GetProperty("cardReleasedAt").ValueKind != JsonValueKind.Null, "card released after every country decided");
        Assert.Equal("Completed", submission.GetProperty("status").GetString());
    }

    [Fact]
    public async Task A_document_the_home_approval_requires_goes_to_the_home_officer_only()
    {
        await using var stack = await StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var home = stack.Client("home");
        var sim = stack.Client("simulators");
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue with one service per country (ADR-053)");
        await TravellerFlow.PublishHomeApprovalVersionAsync(stack, "JM", d => d["attachments"] = JsonNode.Parse("""[{ "code": "bank-statement", "label": { "en": "Bank statement" }, "required": true, "mediaTypes": ["application/pdf"], "maxSizeKb": 5120 }]"""), ct);

        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, sim, $"home-docs-{Guid.NewGuid():N}@example.test", ct));
        await TravellerFlow.ActivateProfileAsync(home, "Keisha", $"Docs{Guid.NewGuid():N}"[..12], $"HD{Random.Shared.Next(1000000, 9999999)}", ct, nationality: "JAM");
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/api/traveller/submissions/first-approval", ct),
            p => p.GetProperty("kind").GetString() == "home" && p.GetProperty("publication").TryGetProperty("attachments", out var a) && a.ValueKind == JsonValueKind.Array && a.GetArrayLength() == 1, "home approval that asks for a bank statement");
        var application = new { consentGiven = true, items = new[] { new { destination = "TT", productCode = "TT-PRECLEARANCE", expedited = false, answers = Answers } } };

        var without = await home.PostAsJsonAsync("/api/traveller/submissions", application, ct);
        Assert.False(without.IsSuccessStatusCode);
        Assert.Contains("Bank statement", await without.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);

        (await home.PostAsJsonAsync("/api/traveller/attachments", new { destination = "*", productCode = "*", requirementCode = "bank-statement", fileName = "statement.pdf", mediaType = "application/pdf", contentBase64 = Convert.ToBase64String("%PDF-1.4 synthetic"u8) }, ct)).EnsureSuccessStatusCode();
        // ADR-097: the home country always receives the employment, the address and the phone, so both come first.
        foreach (var (path, empty, code) in new (string, object, string)[] { ("employer", new { employer = (object?)null }, "employer"), ("contact", new { contact = (object?)null }, "contact") })
        {
            (await home.PutAsJsonAsync($"/api/traveller/profile/{path}", empty, ct)).EnsureSuccessStatusCode();
            var refused = await home.PostAsJsonAsync("/api/traveller/submissions", application, ct);
            Assert.False(refused.IsSuccessStatusCode);
            Assert.Contains($"\"{code}\"", await refused.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
            await TravellerFlow.StateWorkAndContactAsync(home, ct);
        }

        (await home.PostAsJsonAsync("/api/traveller/submissions", application, ct)).EnsureSuccessStatusCode();
        var drafts = await DraftsAsync(home, d => StatusOf(d, "HomeApproval") == "PaymentRequired", "home approval asks for the application fee", ct);
        (await sim.PostAsync($"/payments/v1/checkouts/{drafts.Single(d => d.GetProperty("role").GetString() == "HomeApproval").GetProperty("checkoutUrl").GetString()!.Split('/').Last()}/complete?outcome=paid", null, ct)).EnsureSuccessStatusCode();

        var jmOfficer = await TravellerFlow.SignedInAsync(stack, "JM", "officer@jm.vnti.test");
        var jmCases = await PilotStack.WaitForAsync(() => jmOfficer.GetFromJsonAsync<JsonElement>("/api/countries/JM/applications", ct), q => q.GetArrayLength() == 1, "JM home approval case");
        var jmDetail = await jmOfficer.GetFromJsonAsync<JsonElement>($"/api/countries/JM/applications/{jmCases[0].GetProperty("id").GetGuid()}", ct);
        Assert.Equal("Bank statement", Assert.Single(jmDetail.GetProperty("attachments").EnumerateArray()).GetProperty("label").GetString());

        Assert.Equal("Synthetic Trading Co", jmDetail.GetProperty("package").GetProperty("employer").GetProperty("organisation").GetString());
        Assert.Equal("+18765550100", jmDetail.GetProperty("package").GetProperty("contact").GetProperty("phone").GetString());

        // TT did not ask for any of it, so it does not receive it.
        await DecideAsync(stack, home, "JM", "HomeApproval", grant: true, ct);
        var ttOfficer = await TravellerFlow.SignedInAsync(stack, "TT", "officer@tt.vnti.test");
        var ttCases = await PilotStack.WaitForAsync(() => ttOfficer.GetFromJsonAsync<JsonElement>("/api/countries/TT/applications", ct), q => q.GetArrayLength() == 1, "TT case");
        var ttDetail = await ttOfficer.GetFromJsonAsync<JsonElement>($"/api/countries/TT/applications/{ttCases[0].GetProperty("id").GetGuid()}", ct);
        Assert.Empty(ttDetail.GetProperty("attachments").EnumerateArray());
        foreach (var part in ttDetail.GetProperty("package").EnumerateObject().Where(p => p.Name is "employer" or "contact"))
        {
            Assert.Equal(JsonValueKind.Null, part.Value.ValueKind);
        }

        // Renewal of the chosen countries only: one that is not in the application is refused, the chosen one is asked again.
        await DecideAsync(stack, home, "TT", "Destination", grant: true, ct);
        var granted = (await home.GetFromJsonAsync<JsonElement>("/api/traveller/applications", ct)).EnumerateArray().Single(d => d.GetProperty("role").GetString() == "Destination");
        var renew = $"/api/traveller/submissions/{granted.GetProperty("submissionId").GetGuid()}/renew";
        Assert.Equal(System.Net.HttpStatusCode.Conflict, (await home.PostAsJsonAsync(renew, new { consentGiven = true, applications = new[] { Guid.NewGuid() } }, ct)).StatusCode);
        await TravellerFlow.CheckIdentityAgainAsync(home, () => home.PostAsJsonAsync(renew, new { consentGiven = true, applications = new[] { granted.GetProperty("id").GetGuid() } }, ct), ct);
        (await home.PostAsJsonAsync(renew, new { consentGiven = true, applications = new[] { granted.GetProperty("id").GetGuid() } }, ct)).EnsureSuccessStatusCode();
        var after = await home.GetFromJsonAsync<JsonElement>("/api/traveller/applications", ct);
        Assert.Single(after.EnumerateArray(), d => d.TryGetProperty("renewsDraftId", out var r) && r.ValueKind == JsonValueKind.String && r.GetGuid() == granted.GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task A_home_refusal_stops_the_others_before_they_charge()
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
        var held = await DraftsAsync(home, d => StatusOf(d, "HomeApproval") == "PaymentRequired", "home application fee", ct);
        (await sim.PostAsync($"/payments/v1/checkouts/{held.Single(d => d.GetProperty("role").GetString() == "HomeApproval").GetProperty("checkoutUrl").GetString()!.Split('/').Last()}/complete?outcome=paid", null, ct)).EnsureSuccessStatusCode();

        await DecideAsync(stack, home, "JM", "HomeApproval", grant: false, ct);
        var drafts = await DraftsAsync(home, d => StatusOf(d, "Destination") == "NotForwarded", "TT not sent", ct);
        Assert.False(drafts.Single(d => d.GetProperty("role").GetString() == "Destination").GetProperty("prepaid").GetBoolean());

        // TT never asked for a fee: no order on its node.
        var ttOfficer = await TravellerFlow.SignedInAsync(stack, "TT", "officer@tt.vnti.test");
        Assert.Equal(0, (await ttOfficer.GetFromJsonAsync<JsonElement>("/api/countries/TT/applications", ct)).GetArrayLength());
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
