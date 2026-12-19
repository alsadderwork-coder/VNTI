using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Npgsql;
using Vnti.Api.Common;
using Vnti.Contracts.Credentials;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Assessments;
using Vnti.Infra.Services.Authorisations;
using Vnti.Infra.Services.Catalogue;
using Vnti.Infra.Services.Exchange;
using Vnti.Infra.Services.Integrations;
using Vnti.Infra.Services.Movement;
using Vnti.Infra.Services.Notifications;
using Vnti.Infra.Services.Payments;
using Vnti.Infra.Services.Reporting;
using Vnti.Infra.Services.Scheduling;
using Vnti.Infra.Services.Trips;
using Vnti.Infra.Services.Wallet;
using Vnti.Infra.Settings;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// ADR-033 (market entry changes): national identity card as travel document (R1), link to the national
/// ETA or eVisa system (R2), legal-basis go-live gate (R3), lane enrolment without visa effect (R4) and
/// lane recognition between members (R5). Synthetic data only.
/// </summary>
public sealed class MarketEntryTests(PostgresFixture postgres)
{
    [Fact]
    public async Task An_identity_card_carries_a_linked_application_registered_and_revoked_by_the_national_system()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        // ADR-051: a visitor applying to TT is hosted by TT.
        var home = stack.Client("home-tt");
        var sim = stack.Client("simulators");
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");

        // TT accepts passports and identity cards and links its grants to its national eVisa system.
        await PublishAsync(stack, "TT", "TT visit (ID card, linked)", d =>
        {
            d["travelDocuments"] = new JsonArray("P", "ID");
            d["nationalAuthorisation"] = "linked";
        }, ct);

        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, sim, $"id-card-{Guid.NewGuid():N}@example.test", ct));
        var passport = $"IDP{Random.Shared.Next(1000000, 9999999)}";
        var idCard = $"IDC{Random.Shared.Next(1000000, 9999999)}";
        await TravellerFlow.ActivateProfileAsync(home, "Nadia", $"Card{Guid.NewGuid():N}"[..12], passport, ct);
        (await home.PostAsJsonAsync("/api/traveller/profile/documents", new { documentType = "ID", issuingCountry = "JOR", number = idCard, expiresOn = "2033-06-30" }, ct)).EnsureSuccessStatusCode();

        // JM accepts passports only.
        var refused = await SubmitAsync(home, "JM", "JM-PRECLEARANCE", "ID", ct);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains("travel-document", await refused.Content.ReadAsStringAsync(ct));

        // The national system is down at grant time: the grant stands, verification says pending-national.
        (await sim.PostAsync("/outages/national", null, ct)).EnsureSuccessStatusCode();
        var submitted = await SubmitAsync(home, "TT", "TT-PRECLEARANCE", "ID", ct);
        Assert.True(submitted.IsSuccessStatusCode, await submitted.Content.ReadAsStringAsync(ct));
        await PayAsync(home, sim, "TT", ct);

        // The identity card has no verified chip here, so the case goes to an officer, who grants it.
        var officer = await TravellerFlow.SignedInAsync(stack, "TT", "officer@tt.vnti.test");
        var cases = await PilotStack.WaitForAsync(() => officer.GetFromJsonAsync<JsonElement>("/api/countries/TT/applications?status=UnderReview", ct), q => q.GetArrayLength() == 1, "TT case under review");
        var caseId = cases[0].GetProperty("id").GetGuid();
        var detail = await officer.GetFromJsonAsync<JsonElement>($"/api/countries/TT/applications/{caseId}", ct);
        Assert.Equal("ID", detail.GetProperty("package").GetProperty("document").GetProperty("documentType").GetString());
        (await officer.PostAsync($"/api/countries/TT/applications/{caseId}/claim", null, ct)).EnsureSuccessStatusCode();
        (await officer.PostAsJsonAsync($"/api/countries/TT/applications/{caseId}/decision", new { outcome = "Grant", reasonCode = "criteria-met", reasonText = (string?)null }, ct)).EnsureSuccessStatusCode();
        await TravellerFlow.WaitForStatusAsync(home, "TT", "Granted", ct);

        var pending = await CheckAsync(sim, "border-tt", idCard, ct);
        Assert.Equal("pending-national", pending.GetProperty("result").GetString());
        Assert.Equal("not-authorised", (await CheckAsync(sim, "border-tt", passport, ct)).GetProperty("result").GetString());

        // Back up: the job pass registers it, and verification carries the national reference.
        (await sim.PostAsync("/outages/national", null, ct)).EnsureSuccessStatusCode();
        await ExecuteAsync(stack.NodeDatabases["TT"], "UPDATE authorisation SET national_sync_due_at = now() - interval '1 minute' WHERE national_sync_due_at IS NOT NULL", ct);
        await stack.Nodes["TT"].Services.GetRequiredService<NodeJobsWorker>().RunOnceAsync(ct);
        var authorised = await CheckAsync(sim, "border-tt", idCard, ct);
        Assert.Equal("authorised", authorised.GetProperty("result").GetString());
        var number = authorised.GetProperty("authorisationNumber").GetString()!;
        Assert.Equal($"NAT-TT-{number}", authorised.GetProperty("nationalReference").GetString());
        Assert.True(authorised.GetProperty("visaEffect").GetBoolean());
        var record = await sim.GetFromJsonAsync<JsonElement>($"/national/v1/TT/authorisations/{number}", ct);
        Assert.Equal("ID", record.GetProperty("documentType").GetString());
        Assert.Equal(idCard, record.GetProperty("documentNumber").GetString());

        // The credential binds the identity card.
        var supervisor = await TravellerFlow.SignedInAsync(stack, "TT", "supervisor@tt.vnti.test");
        var listed = (await supervisor.GetFromJsonAsync<JsonElement>("/api/countries/TT/authorisations", ct)).EnumerateArray().Single(a => a.GetProperty("authorisationNumber").GetString() == number);
        Assert.Equal("ID", listed.GetProperty("documentType").GetString());
        Assert.Equal("Synced", listed.GetProperty("national").GetProperty("state").GetString());

        // A wrongly signed callback is refused; the national system's signed revocation revokes the authorisation.
        var forged = await stack.IntegrationClient("TT").PostAsJsonAsync("/national/v1/revocations", new { reference = $"NAT-TT-{number}", status = "revoked" }, ct);
        Assert.Equal(HttpStatusCode.Unauthorized, forged.StatusCode);
        var revoked = await sim.PostAsJsonAsync($"/national/v1/TT/authorisations/{number}/revoke", new { reason = "synthetic overstay record" }, ct);
        Assert.True(revoked.IsSuccessStatusCode, await revoked.Content.ReadAsStringAsync(ct));
        Assert.Equal("not-authorised", (await CheckAsync(sim, "border-tt", idCard, ct)).GetProperty("result").GetString());
        await TravellerFlow.WaitForStatusAsync(home, "TT", "Revoked", ct);
    }

    [Fact]
    public async Task The_legal_basis_register_gates_publication_and_intake()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var home = stack.Client("home");
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");
        // JM's products reach TT's home service once TT's grant to JM is in place (ADR-047); the application below needs them there.
        var ttHome = stack.Client("home-tt");
        await PilotStack.WaitForAsync(() => ttHome.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror at TT");

        var admin = await TravellerFlow.SignedInAsync(stack, "JM", "admin@jm.vnti.test");
        var register = await admin.GetFromJsonAsync<JsonElement>("/api/countries/JM/legal-basis", ct);
        Assert.Empty(register.GetProperty("goLiveProblems").EnumerateArray());
        Assert.Contains("SYNTHETIC", register.GetProperty("exchange").GetProperty("TT").GetString(), StringComparison.Ordinal);
        var officer = await TravellerFlow.SignedInAsync(stack, "JM", "officer@jm.vnti.test");
        Assert.Equal(HttpStatusCode.Forbidden, (await officer.GetAsync("/api/countries/JM/legal-basis", ct)).StatusCode);

        // The JM-TT exchange instrument lapses.
        // Configuration of the deployment: both of its processes (ADR-044) see the change.
        foreach (var settings in stack.NodeSettings("JM"))
        {
            settings.LegalBasis.Exchange.Remove("TT");
        }

        register = await admin.GetFromJsonAsync<JsonElement>("/api/countries/JM/legal-basis", ct);
        Assert.Contains("no data exchange instrument with TT", register.GetProperty("goLiveProblems").EnumerateArray().Select(p => p.GetString()));

        // No publication.
        var supervisor = await TravellerFlow.SignedInAsync(stack, "JM", "supervisor@jm.vnti.test");
        var current = (await supervisor.GetFromJsonAsync<JsonElement>("/api/countries/JM/products", ct)).EnumerateArray().First(p => p.GetProperty("status").GetString() == "Published");
        var created = await supervisor.PostAsJsonAsync("/api/countries/JM/products", new { productCode = current.GetProperty("productCode").GetString(), name = "JM blocked", definition = JsonNode.Parse(current.GetProperty("definitionJson").GetString()!) }, ct);
        created.EnsureSuccessStatusCode();
        var draftId = (await created.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("id").GetGuid();
        var blocked = await supervisor.PostAsJsonAsync($"/api/countries/JM/products/{draftId}/publish", new { changeNote = "Integration test change" }, ct);
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        Assert.Contains("legal-basis-incomplete", await blocked.Content.ReadAsStringAsync(ct));

        // No application from TT's home service; JM's own home service still applies.
        var sim = stack.Client("simulators");
        PilotStack.UseToken(ttHome, await TravellerFlow.RegisterAndSignInAsync(ttHome, sim, $"no-basis-{Guid.NewGuid():N}@example.test", ct));
        await TravellerFlow.ActivateProfileAsync(ttHome, "Omar", $"Basis{Guid.NewGuid():N}"[..12], $"LB{Random.Shared.Next(1000000, 9999999)}", ct);
        // ADR-051: TT holds this visitor's profile, so TT is in the application and decides first; JM's line follows.
        var both = await ttHome.PostAsJsonAsync("/api/traveller/submissions", new
        {
            consentGiven = true,
            items = new[]
            {
                new { destination = "TT", productCode = "TT-PRECLEARANCE", expedited = false, priority = false, answers = TravellerFlow.Answers, travelDocument = (string?)null },
                new { destination = "JM", productCode = "JM-PRECLEARANCE", expedited = false, priority = false, answers = TravellerFlow.Answers, travelDocument = (string?)null },
            },
        }, ct);
        Assert.True(both.IsSuccessStatusCode, await both.Content.ReadAsStringAsync(ct));
        await PayAsync(ttHome, sim, "TT", ct);
        var notAccepted = await TravellerFlow.WaitForStatusAsync(ttHome, "JM", "NotAccepted", ct);
        Assert.Contains("no data exchange agreement", notAccepted.Single(d => d.GetProperty("destination").GetString() == "JM").GetRawText());
    }

    [Fact]
    public async Task A_lane_enrolment_has_no_visa_effect_and_a_recognising_member_admits_it_to_its_lanes()
    {
        await using var stack = await PilotStack.StartAsync(postgres, (country, builder) =>
        {
            // ADR-061 (A257): the test traveller declared a visit, so is partially verified; these countries give such travellers lanes.
            builder.UseSetting("Node:Programme:PartiallyVerified:FastTrack", "true");
            if (country == "TT")
            {
                builder.UseSetting("Node:Programme:Participation", "lanesOnly");
            }
        });
        var ct = TestContext.Current.CancellationToken;
        // ADR-051: a visitor applying to TT is hosted by TT.
        var home = stack.Client("home-tt");
        var sim = stack.Client("simulators");
        var tt = stack.Client("TT");
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");
        await PilotStack.WaitForAsync(
            () => home.GetFromJsonAsync<JsonElement>("/country-profiles", ct),
            p => p.EnumerateArray().Any(c => c.GetProperty("country").GetString() == "JM" && c.GetProperty("laneRecognition").EnumerateArray().Any(x => x.GetString() == "TT")),
            "JM recognises TT lanes");

        // Lanes-only TT offers a lane enrolment: no visa effect, lanes only.
        await PublishAsync(stack, "TT", "TT lane enrolment", d =>
        {
            d["kind"] = "laneEnrolment";
            d["benefits"] = new JsonObject { ["fastTrackLanes"] = true };
        }, ct);

        var email = $"lanes-{Guid.NewGuid():N}@example.test";
        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, sim, email, ct));
        var passport = $"LN{Random.Shared.Next(1000000, 9999999)}";
        await TravellerFlow.ActivateProfileAsync(home, "Karim", $"Lane{Guid.NewGuid():N}"[..12], passport, ct);
        var submitted = await SubmitAsync(home, "TT", "TT-PRECLEARANCE", null, ct);
        Assert.True(submitted.IsSuccessStatusCode, await submitted.Content.ReadAsStringAsync(ct));
        await PayAsync(home, sim, "TT", ct);
        var draft = (await PilotStack.WaitForAsync(() => TravellerFlow.WaitForStatusAsync(home, "TT", "Granted", ct), d => d.Single().TryGetProperty("walletOffer", out var o) && o.ValueKind == JsonValueKind.String, "wallet offer")).Single();

        var check = await CheckAsync(sim, "border-tt", passport, ct);
        Assert.Equal("lane-enrolment", check.GetProperty("result").GetString());
        Assert.False(check.GetProperty("visaEffect").GetBoolean());

        // The wallet credential says no visa effect.
        var (issuer, code) = WalletProtocol.ReadOffer(draft.GetProperty("walletOffer").GetString()!);
        using var dpop = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var txCode = await WalletProtocol.TxCodeAsync(home, sim, email, draft.GetProperty("id").GetGuid(), ct);
        var accessToken = (await WalletProtocol.TokenAsync(tt, issuer, code, txCode, dpop, ct)).Body.GetProperty("access_token").GetString()!;
        using var holder = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var sdJwt = (await WalletProtocol.IssueAsync(tt, issuer, accessToken, dpop, holder, issuer, ct)).Body.GetProperty("credentials")[0].GetProperty("credential").GetString()!;
        var issued = await CredentialVerifier.VerifyIssuedAsync(sdJwt, IssuerTrust.FromRoots(stack.CredentialRoots("TT")), issuer, CredentialProtocol.AuthorisationVct, DateTimeOffset.UtcNow);
        Assert.False(issued.Claims.Visible["visa_effect"]!.GetValue<bool>());
        Assert.True(issued.Claims.Visible["fast_track"]!.GetValue<bool>());

        // At a JM border: lane-recognised, checked against TT's CA and TT's own status list.
        var border = stack.Secrets.Verifiers.Single(v => v.Country == "JM" && v.ClaimSet == "border");
        var jm = await VerifierAsync(stack, "JM", border.ClientId, border.PrivateKeyPath, ct);
        var outcome = await PresentAsync(stack, jm, sdJwt, holder, ct);
        Assert.Equal("completed", outcome.GetProperty("status").GetString());
        Assert.Equal("lane-recognised", outcome.GetProperty("result").GetString());
        Assert.Equal("TT", outcome.GetProperty("destination").GetString());
        Assert.Equal(passport, outcome.GetProperty("claims").GetProperty("document_number").GetString());

        // TT suspends it: JM reads that from TT's status list.
        var supervisor = await TravellerFlow.SignedInAsync(stack, "TT", "supervisor@tt.vnti.test");
        var authorisation = (await supervisor.GetFromJsonAsync<JsonElement>("/api/countries/TT/authorisations", ct)).EnumerateArray().Single();
        Assert.False(authorisation.GetProperty("visaEffect").GetBoolean());
        (await supervisor.PostAsJsonAsync($"/api/countries/TT/authorisations/{authorisation.GetProperty("id").GetGuid()}/status", new { status = "Suspended", reasonCode = "new-information", note = "Synthetic check." }, ct)).EnsureSuccessStatusCode();
        jm = await VerifierAsync(stack, "JM", border.ClientId, border.PrivateKeyPath, ct);
        Assert.Equal("not-lane-eligible", (await PresentAsync(stack, jm, sdJwt, holder, ct)).GetProperty("result").GetString());
    }

    private static async Task<JsonElement> PresentAsync(PilotStack stack, HttpClient verifier, string sdJwt, ECDsa holder, CancellationToken ct)
    {
        var node = stack.Client("JM");
        var start = await (await verifier.PostAsync("/api/countries/JM/presentations", null, ct)).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>(ct);
        var reference = Openid4Vp.ParseRequestReference(start.GetProperty("authorizationRequest").GetString()!) ?? throw new InvalidOperationException("expected a request by reference");
        var requestObject = await node.GetStringAsync(new Uri(reference.RequestUri).PathAndQuery, ct);
        var request = await Openid4Vp.ReadRequestObjectAsync(requestObject, reference.ClientId, stack.CredentialRoots("JM"), DateTimeOffset.UtcNow);
        var presentation = Holder.Present(sdJwt, Holder.DisclosableClaims(sdJwt), holder, request.ClientId, request.Nonce, DateTimeOffset.UtcNow);
        var response = await node.PostAsync("/oid4vp/response", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["response"] = Openid4Vp.EncryptResponse(request, new JsonObject { ["vp_token"] = JsonNode.Parse(Openid4Vp.VpToken(request.CredentialQueryId, presentation)) }),
        }), ct);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(ct));
        return await verifier.GetFromJsonAsync<JsonElement>($"/api/countries/JM/presentations/{start.GetProperty("id").GetGuid()}", ct);
    }

    private static async Task<HttpClient> VerifierAsync(PilotStack stack, string country, string clientId, string keyPath, CancellationToken ct)
    {
        var client = stack.Client(country);
        using var integration = stack.IntegrationClient(country);
        using var rsa = RSA.Create();
        rsa.ImportFromPem(await File.ReadAllTextAsync(keyPath, ct));
        var now = DateTime.UtcNow;
        var assertion = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = clientId,
            Audience = $"http://node-{country.ToLowerInvariant()}-integration/verification/v1/token",
            IssuedAt = now,
            NotBefore = now,
            Expires = now.AddMinutes(2),
            Claims = new Dictionary<string, object> { ["sub"] = clientId, ["jti"] = Guid.NewGuid().ToString("N") },
            SigningCredentials = new SigningCredentials(new RsaSecurityKey(rsa.ExportParameters(true)), SecurityAlgorithms.RsaSha256),
        });
        var response = await integration.PostAsync("/verification/v1/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "client_credentials",
            ["client_assertion_type"] = "urn:ietf:params:oauth:client-assertion-type:jwt-bearer",
            ["client_assertion"] = assertion,
        }), ct);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.True(response.IsSuccessStatusCode, body.GetRawText());
        PilotStack.UseToken(client, body.GetProperty("access_token").GetString()!);
        return client;
    }

    private static async Task PublishAsync(PilotStack stack, string country, string name, Action<JsonObject> change, CancellationToken ct)
    {
        var lower = country.ToLowerInvariant();
        var supervisor = await TravellerFlow.SignedInAsync(stack, country, $"supervisor@{lower}.vnti.test");
        var current = (await supervisor.GetFromJsonAsync<JsonElement>($"/api/countries/{country}/products", ct)).EnumerateArray().First(p => p.GetProperty("status").GetString() == "Published");
        var definition = JsonNode.Parse(current.GetProperty("definitionJson").GetString()!)!.AsObject();
        change(definition);
        var created = await supervisor.PostAsJsonAsync($"/api/countries/{country}/products", new { productCode = current.GetProperty("productCode").GetString(), name, definition }, ct);
        Assert.True(created.IsSuccessStatusCode, await created.Content.ReadAsStringAsync(ct));
        var draftId = (await created.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("id").GetGuid();
        var requested = await supervisor.PostAsJsonAsync($"/api/countries/{country}/products/{draftId}/publish", new { changeNote = "Integration test change" }, ct);
        Assert.True(requested.IsSuccessStatusCode, await requested.Content.ReadAsStringAsync(ct));
        var second = await TravellerFlow.SignedInAsync(stack, country, $"supervisor2@{lower}.vnti.test");
        (await second.PostAsync($"/api/countries/{country}/products/{draftId}/approve", null, ct)).EnsureSuccessStatusCode();
        foreach (var client in new[] { "home", "home-tt" })
        {
            var home = stack.Client(client);
            await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.EnumerateArray().Any(p => p.GetProperty("name").GetString() == name), $"{name} in {client} catalogue");
        }
    }

    private static Task<HttpResponseMessage> SubmitAsync(HttpClient home, string destination, string product, string? travelDocument, CancellationToken ct) =>
        home.PostAsJsonAsync("/api/traveller/submissions", new
        {
            consentGiven = true,
            items = new[] { new { destination, productCode = product, expedited = false, priority = false, answers = TravellerFlow.Answers, travelDocument } },
        }, ct);

    private static async Task PayAsync(HttpClient home, HttpClient sim, string destination, CancellationToken ct)
    {
        var drafts = await TravellerFlow.WaitForStatusAsync(home, destination, "PaymentRequired", ct);
        var checkoutId = drafts.Single(d => d.GetProperty("destination").GetString() == destination && d.GetProperty("status").GetString() == "PaymentRequired").GetProperty("checkoutUrl").GetString()!.Split('/').Last();
        (await sim.PostAsync($"/payments/v1/checkouts/{checkoutId}/complete?outcome=paid", null, ct)).EnsureSuccessStatusCode();
    }

    private static async Task<JsonElement> CheckAsync(HttpClient sim, string clientId, string number, CancellationToken ct)
    {
        using var response = await sim.PostAsJsonAsync("/verifier/v1/check", new { clientId, documentNumber = number, issuingCountry = "JOR" }, ct);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(ct));
        return await response.Content.ReadFromJsonAsync<JsonElement>(ct);
    }

    private static async Task ExecuteAsync(string connectionString, string sql, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(ct);
    }
}
