using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// The pilot walkthrough end to end (SRS 7, ADR-021): register, verify identity, apply to two
/// destinations in one submission, pay through the simulator, automated grant in TT, officer
/// review with a request for information in JM, credentials, carrier verification, passport
/// replacement and re-link, deduplication review, and intact audit chains. Synthetic data only.
/// </summary>
public sealed class PilotWalkthroughTests(PostgresFixture postgres)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task Traveller_applies_to_two_destinations_and_both_decide_independently()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var home = stack.Client("home-tt");
        var sim = stack.Client("simulators");

        // Catalogue: both nodes published their sample product to the home.
        var catalogue = await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");
        Assert.Contains(catalogue.EnumerateArray(), p => p.GetProperty("destination").GetString() == "JM");
        // ADR-074: JM's seeded pre-clearance is free; this walkthrough exercises a paid, expedited destination.
        await TravellerFlow.PublishVersionAsync(stack, "JM", TravellerFlow.PayingJm, ct, home);

        // Register, verify e-mail from the simulator mailbox, sign in.
        var email = $"traveller-{Guid.NewGuid():N}@example.test";
        var token = await RegisterAndSignInAsync(home, sim, email, ct);
        PilotStack.UseToken(home, token);

        // Profile, passport, identity verification.
        (await home.PutAsJsonAsync("/api/traveller/profile/personal", new { declaresLatestVisit = true, givenNames = "Amal", surname = "Synthetic", dateOfBirth = "1990-04-12", nationality = "JOR" }, ct)).EnsureSuccessStatusCode();
        (await home.PostAsJsonAsync("/api/traveller/profile/documents", new { documentType = "P", issuingCountry = "JOR", number = "E2E1234567", expiresOn = "2034-01-01" }, ct)).EnsureSuccessStatusCode();
        var verified = await (await home.PostAsJsonAsync("/api/traveller/profile/verify-identity", new { faceToken = $"face-{Guid.NewGuid():N}" }, ct)).Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.Equal("Active", verified.GetProperty("status").GetString());

        // Financial evidence by an authorised bank connection (FR-FIN-016); only JM's product receives it.
        var bank = await (await home.PostAsJsonAsync("/api/traveller/financial/open-banking", new { bankId = "synthetic-bank-a" }, ct)).Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.Empty(bank.GetProperty("issues").EnumerateArray());

        // One submission, two destinations; JM expedited.
        var answers = new Dictionary<string, string>();
        var submit = await home.PostAsJsonAsync("/api/traveller/submissions", new
        {
            consentGiven = true,
            items = new[]
            {
                new { destination = "JM", productCode = "JM-PRECLEARANCE", expedited = true, answers, primary = false }, // ADR-051: hosted by TT, which decides first
                new { destination = "TT", productCode = "TT-PRECLEARANCE", expedited = false, answers, primary = true },
            },
        }, ct);
        submit.EnsureSuccessStatusCode();

        // ADR-049: the traveller is a citizen of a country that is not a member and chose TT as primary country. TT
        // decides first; JM waits for approval and receives the application only after TT approves.
        var drafts = await WaitForDraftsAsync(home, d => Status(d, "TT") == "PaymentRequired", "TT payment required", ct);
        Assert.Equal("WaitingForApproval", Status(drafts, "JM"));
        var tt = drafts.Single(d => d.GetProperty("destination").GetString() == "TT");
        // Destination lines plus the operator's platform fee (ADR-032 A4): TT 200 + 15.
        Assert.Equal(215m, tt.GetProperty("quote").GetProperty("total").GetDecimal());
        var submissions = await home.GetFromJsonAsync<JsonElement>("/api/traveller/submissions", ct);
        Assert.Equal("PaymentRequired", submissions[0].GetProperty("status").GetString());
        Assert.Equal("TT", submissions[0].GetProperty("firstApprover").GetString());
        (await sim.PostAsync($"/payments/v1/checkouts/{tt.GetProperty("checkoutUrl").GetString()!.Split('/').Last()}/complete?outcome=paid", null, ct)).EnsureSuccessStatusCode();

        // JM prices independently once it receives the application, with the expedite line: 300 + 150 + 30 (expedited).
        drafts = await WaitForDraftsAsync(home, d => Status(d, "JM") == "PaymentRequired", "JM payment required", ct);
        var jm = drafts.Single(d => d.GetProperty("destination").GetString() == "JM");
        Assert.Equal(480m, jm.GetProperty("quote").GetProperty("total").GetDecimal());
        (await sim.PostAsync($"/payments/v1/checkouts/{jm.GetProperty("checkoutUrl").GetString()!.Split('/').Last()}/complete?outcome=paid", null, ct)).EnsureSuccessStatusCode();

        // TT grants automatically (every finding Satisfied); JM waits for an officer.
        drafts = await WaitForDraftsAsync(home, d => Status(d, "TT") == "Granted" && Status(d, "JM") == "InAssessment", "TT granted, JM in assessment", ct);
        var ttCredential = drafts.Single(d => d.GetProperty("destination").GetString() == "TT").GetProperty("credentialJws").GetString()!;
        await AssertCredentialAsync(stack.Client("TT"), ttCredential, "https://node-tt.vnti.test");

        // JM officer: queue, case with per-dimension findings, claim, request information.
        var jmNode = stack.Client("JM");
        PilotStack.UseToken(jmNode, await PilotStack.SignInAsync(jmNode, "/auth/v1/login", "officer@jm.vnti.test", PilotStack.Password));
        var queue = await PilotStack.WaitForAsync(() => jmNode.GetFromJsonAsync<JsonElement>("/api/countries/JM/applications?status=UnderReview", ct), q => q.GetArrayLength() == 1, "JM review queue");
        var caseId = queue[0].GetProperty("id").GetGuid();
        var detail = await jmNode.GetFromJsonAsync<JsonElement>($"/api/countries/JM/applications/{caseId}", ct);
        var findings = detail.GetProperty("findings").EnumerateArray().ToList();
        // ADR-063 (walkthrough item 14): the pre-clearance no longer asks stay, funds or dates, so the rules on those
        // answers moved to trip clearance (stay) or the country rules (passport validity at submission).
        Assert.Equal(8, findings.Count);
        Assert.Equal(3, findings.Select(f => f.GetProperty("dimension").GetString()).Distinct().Count());
        Assert.All(findings, f => Assert.Equal("Satisfied", f.GetProperty("outcome").GetString()));
        Assert.False(detail.GetProperty("summary").TryGetProperty("score", out _));
        Assert.True(detail.GetProperty("package").GetProperty("financial").GetProperty("sourceVerified").GetBoolean());

        (await jmNode.PostAsync($"/api/countries/JM/applications/{caseId}/claim", null, ct)).EnsureSuccessStatusCode();
        (await jmNode.PostAsJsonAsync($"/api/countries/JM/applications/{caseId}/information-requests", new { question = "Please state your accommodation.", respondWithinDays = 7 }, ct)).EnsureSuccessStatusCode();

        // Traveller answers through the home.
        drafts = await WaitForDraftsAsync(home, d => Status(d, "JM") == "InformationRequested", "JM information request", ct);
        jm = drafts.Single(d => d.GetProperty("destination").GetString() == "JM");
        var requestId = jm.GetProperty("informationRequest").GetProperty("id").GetGuid();
        (await home.PostAsJsonAsync($"/api/traveller/applications/{jm.GetProperty("id").GetGuid()}/response", new { informationRequestId = requestId, response = "Hotel booked for the whole stay." }, ct)).EnsureSuccessStatusCode();

        // Officer grants.
        await PilotStack.WaitForAsync(() => jmNode.GetFromJsonAsync<JsonElement>("/api/countries/JM/applications?status=UnderReview", ct), q => q.GetArrayLength() == 1, "JM back under review");
        (await jmNode.PostAsync($"/api/countries/JM/applications/{caseId}/claim", null, ct)).EnsureSuccessStatusCode();
        (await jmNode.PostAsJsonAsync($"/api/countries/JM/applications/{caseId}/decision", new { outcome = "Grant", reasonCode = "criteria-met", reasonText = (string?)null }, ct)).EnsureSuccessStatusCode();
        drafts = await WaitForDraftsAsync(home, d => Status(d, "JM") == "Granted", "JM granted", ct);
        jm = drafts.Single(d => d.GetProperty("destination").GetString() == "JM");
        await AssertCredentialAsync(jmNode, jm.GetProperty("credentialJws").GetString()!, "https://node-jm.vnti.test");

        // A carrier checks the passport: authorised, minimum disclosure.
        var carrier = await CheckAsync(sim, "carrier-jm", "E2E1234567", "JOR", ct);
        Assert.Equal("authorised", carrier.GetProperty("result").GetString());
        Assert.Equal(JsonValueKind.Null, carrier.GetProperty("holderName").ValueKind);
        var border = await CheckAsync(sim, "border-jm", "E2E1234567", "JOR", ct);
        Assert.Equal("AMAL SYNTHETIC", border.GetProperty("holderName").GetString());

        // Passport replaced: both authorisations need re-link, the old passport no longer verifies.
        (await home.PostAsJsonAsync("/api/traveller/profile/documents", new { documentType = "P", issuingCountry = "JOR", number = "E2E7654321", expiresOn = "2035-06-30" }, ct)).EnsureSuccessStatusCode();
        await WaitForDraftsAsync(home, d => Status(d, "JM") == "RequiresRelink" && Status(d, "TT") == "RequiresRelink", "re-link required", ct);
        Assert.Equal("not-authorised", (await CheckAsync(sim, "carrier-jm", "E2E1234567", "JOR", ct)).GetProperty("result").GetString());
        Assert.Equal("requires-relink", (await CheckAsync(sim, "border-jm", "E2E1234567", "JOR", ct)).GetProperty("result").GetString());

        (await home.PostAsJsonAsync("/api/traveller/profile/verify-identity", new { faceToken = "same-person-new-passport" }, ct)).EnsureSuccessStatusCode();
        (await home.PostAsync($"/api/traveller/applications/{jm.GetProperty("id").GetGuid()}/relink", null, ct)).EnsureSuccessStatusCode();
        await WaitForDraftsAsync(home, d => Status(d, "JM") == "Granted", "JM re-linked", ct);
        Assert.Equal("authorised", (await CheckAsync(sim, "carrier-jm", "E2E7654321", "JOR", ct)).GetProperty("result").GetString());
        Assert.Equal("not-authorised", (await CheckAsync(sim, "carrier-tt", "E2E7654321", "JOR", ct)).GetProperty("result").GetString());

        // The traveller received notifications.
        var mail = await sim.GetFromJsonAsync<JsonElement>($"/notifications/v1/messages?to={Uri.EscapeDataString(email)}", ct);
        Assert.True(mail.GetArrayLength() >= 5);

        // Every audit chain is intact.
        var supervisor = stack.Client("JM");
        PilotStack.UseToken(supervisor, await PilotStack.SignInAsync(supervisor, "/auth/v1/login", "supervisor@jm.vnti.test", PilotStack.Password));
        var chain = await supervisor.GetFromJsonAsync<JsonElement>("/api/countries/JM/audit/verify", ct);
        Assert.True(chain.GetProperty("isIntact").GetBoolean());
        var platform = stack.Client("home-tt");
        PilotStack.UseToken(platform, await PilotStack.SignInAsync(platform, "/auth/v1/platform/login", "reviewer@platform.vnti.test", PilotStack.Password));
        var homeChains = await platform.GetFromJsonAsync<JsonElement>("/api/platform/audit/verify", ct);
        Assert.True(homeChains.GetProperty("home").GetProperty("isIntact").GetBoolean());
        Assert.True(homeChains.GetProperty("vault").GetProperty("isIntact").GetBoolean());
    }

    [Fact]
    public async Task Possible_screening_match_goes_to_an_officer_never_to_automated_refusal_and_duplicates_are_reviewed()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var home = stack.Client("home-tt");
        var sim = stack.Client("simulators");
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");

        // First traveller: surname triggers a screening possible match in the simulator.
        var face = $"face-{Guid.NewGuid():N}";
        PilotStack.UseToken(home, await RegisterAndSignInAsync(home, sim, $"watch-{Guid.NewGuid():N}@example.test", ct));
        (await home.PutAsJsonAsync("/api/traveller/profile/personal", new { declaresLatestVisit = true, givenNames = "Omar", surname = "Watchlisted", dateOfBirth = "1985-01-01", nationality = "EGY" }, ct)).EnsureSuccessStatusCode();
        (await home.PostAsJsonAsync("/api/traveller/profile/documents", new { documentType = "P", issuingCountry = "EGY", number = "WATCH0001", expiresOn = "2033-01-01" }, ct)).EnsureSuccessStatusCode();
        (await home.PostAsJsonAsync("/api/traveller/profile/verify-identity", new { faceToken = face }, ct)).EnsureSuccessStatusCode();
        var answers = new Dictionary<string, string>();
        (await home.PostAsJsonAsync("/api/traveller/submissions", new { consentGiven = true, items = new[] { new { destination = "TT", productCode = "TT-PRECLEARANCE", expedited = false, answers } } }, ct)).EnsureSuccessStatusCode();
        var drafts = await WaitForDraftsAsync(home, d => Status(d, "TT") == "PaymentRequired", "payment", ct);
        var checkoutId = drafts[0].GetProperty("checkoutUrl").GetString()!.Split('/').Last();
        (await sim.PostAsync($"/payments/v1/checkouts/{checkoutId}/complete?outcome=paid", null, ct)).EnsureSuccessStatusCode();

        var ttNode = stack.Client("TT");
        PilotStack.UseToken(ttNode, await PilotStack.SignInAsync(ttNode, "/auth/v1/login", "officer@tt.vnti.test", PilotStack.Password));
        var queue = await PilotStack.WaitForAsync(() => ttNode.GetFromJsonAsync<JsonElement>("/api/countries/TT/applications?status=UnderReview", ct), q => q.GetArrayLength() == 1, "TT review queue");
        var detail = await ttNode.GetFromJsonAsync<JsonElement>($"/api/countries/TT/applications/{queue[0].GetProperty("id").GetGuid()}", ct);
        var screening = detail.GetProperty("findings").EnumerateArray().Single(f => f.GetProperty("ruleId").GetString() == "screening");
        Assert.Equal("ReviewRequired", screening.GetProperty("outcome").GetString());
        Assert.Equal(JsonValueKind.Null, detail.GetProperty("decision").ValueKind);

        // Refusal needs a human with an explanation.
        var caseId = queue[0].GetProperty("id").GetGuid();
        await ttNode.PostAsync($"/api/countries/TT/applications/{caseId}/claim", null, ct); // OP item 6: claim before acting
        var noReason = await ttNode.PostAsJsonAsync($"/api/countries/TT/applications/{caseId}/decision", new { outcome = "Refuse", reasonCode = "entry-rules", reasonText = "" }, ct);
        Assert.Equal(HttpStatusCode.BadRequest, noReason.StatusCode);
        await ttNode.PostAsync($"/api/countries/TT/applications/{caseId}/claim", null, ct); // OP item 6: claim before acting
        (await ttNode.PostAsJsonAsync($"/api/countries/TT/applications/{caseId}/decision", new { outcome = "Refuse", reasonCode = "entry-rules", reasonText = "Possible match confirmed by the officer." }, ct)).EnsureSuccessStatusCode();
        await WaitForDraftsAsync(home, d => Status(d, "TT") == "Refused", "TT refused", ct);

        // Second account with the same name, date of birth and nationality: exact identity lookup, reviewer decides (ADR-030, no face gallery).
        var second = stack.Client("home-tt");
        PilotStack.UseToken(second, await RegisterAndSignInAsync(second, sim, $"twin-{Guid.NewGuid():N}@example.test", ct));
        (await second.PutAsJsonAsync("/api/traveller/profile/personal", new { declaresLatestVisit = true, givenNames = "Omar", surname = "Watchlisted", dateOfBirth = "1985-01-01", nationality = "EGY" }, ct)).EnsureSuccessStatusCode();
        (await second.PostAsJsonAsync("/api/traveller/profile/documents", new { documentType = "P", issuingCountry = "EGY", number = "TWIN0002", expiresOn = "2033-01-01" }, ct)).EnsureSuccessStatusCode();
        var held = await (await second.PostAsJsonAsync("/api/traveller/profile/verify-identity", new { faceToken = $"face-{Guid.NewGuid():N}" }, ct)).Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.Equal("DuplicateReview", held.GetProperty("status").GetString());

        // The same passport cannot be put on a second profile.
        var taken = await second.PostAsJsonAsync("/api/traveller/profile/documents", new { documentType = "P", issuingCountry = "EGY", number = "WATCH0001", expiresOn = "2033-01-01" }, ct);
        Assert.Equal(HttpStatusCode.Conflict, taken.StatusCode);

        var platform = stack.Client("home-tt");
        PilotStack.UseToken(platform, await PilotStack.SignInAsync(platform, "/auth/v1/platform/login", "reviewer@platform.vnti.test", PilotStack.Password));
        var reviews = await platform.GetFromJsonAsync<JsonElement>("/api/platform/duplicates", ct);
        Assert.Equal(1, reviews.GetArrayLength());
        (await platform.PostAsJsonAsync($"/api/platform/duplicates/{reviews[0].GetProperty("id").GetGuid()}/resolve", new { duplicate = false, reason = "Different people with the same name and date of birth; distinct passports." }, ct)).EnsureSuccessStatusCode();
        var released = await second.GetFromJsonAsync<JsonElement>("/api/traveller/profile", ct);
        Assert.Equal("Active", released.GetProperty("status").GetString());

        // A traveller token is useless at a node, and an officer token of JM is refused by TT.
        Assert.Equal(HttpStatusCode.Unauthorized, (await WithToken(stack.Client("TT"), second.DefaultRequestHeaders.Authorization!.Parameter!).GetAsync("/api/countries/TT/applications", ct)).StatusCode);
        var jmToken = await PilotStack.SignInAsync(stack.Client("JM"), "/auth/v1/login", "officer@jm.vnti.test", PilotStack.Password);
        Assert.Equal(HttpStatusCode.Unauthorized, (await WithToken(stack.Client("TT"), jmToken).GetAsync("/api/countries/TT/applications", ct)).StatusCode);
    }

    private static HttpClient WithToken(HttpClient client, string token)
    {
        PilotStack.UseToken(client, token);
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

    private static async Task<JsonElement> CheckAsync(HttpClient sim, string clientId, string number, string issuing, CancellationToken ct)
    {
        using var response = await sim.PostAsJsonAsync("/verifier/v1/check", new { clientId, documentNumber = number, issuingCountry = issuing }, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<JsonElement>(Json, ct);
    }

    private static async Task AssertCredentialAsync(HttpClient node, string credential, string issuer)
    {
        var jwks = new JsonWebKeySet(await node.GetStringAsync("/.well-known/credential-jwks.json"));
        var result = await new JsonWebTokenHandler().ValidateTokenAsync(credential, new TokenValidationParameters
        {
            ValidIssuer = issuer,
            ValidateAudience = false,
            IssuerSigningKeys = jwks.GetSigningKeys(),
            ValidTypes = ["vnti-authz+jwt"],
        });
        Assert.True(result.IsValid, result.Exception?.Message);
    }
}
