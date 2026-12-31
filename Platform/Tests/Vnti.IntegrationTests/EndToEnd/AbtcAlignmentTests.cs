using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Vnti.Api.Common;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// ADR-028 (APEC Business Travel Card alignment): the combined card, a service that requires a first approval (OP item 25),
/// lanes-only participation, priority and fast-track, employer changes, lost-device reset, expiry
/// reminders and one-step renewal. Synthetic data only.
/// </summary>
public sealed class AbtcAlignmentTests(PostgresFixture postgres)
{
    private const string Lanes = "Synthetic fast-track lanes at all international airports (test only)";

    [Fact]
    public async Task A_service_that_requires_a_first_approval_cannot_be_the_first_approval_itself()
    {
        // OP item 25 (replaces the home-country attestation): without a home approval product at JM and with no
        // primary country, nobody approves before TT, so TT's service that requires it cannot be applied for.
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var home = stack.Client("home");
        var sim = stack.Client("simulators");
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");
        await PublishAsync(stack, "TT", "TT visit (first approval required)", d => d["firstApproval"] = "required", ct);
        await PilotStack.WaitForAsync(
            () => home.GetFromJsonAsync<JsonElement>("/catalogue", ct),
            c => c.EnumerateArray().Any(e => e.GetProperty("destination").GetString() == "TT" && e.GetProperty("publication").GetProperty("firstApproval").GetString() == "required"),
            "TT requires a first approval");

        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, sim, $"abtc-first-{Guid.NewGuid():N}@example.test", ct));
        await TravellerFlow.ActivateProfileAsync(home, "Salem", $"First{Guid.NewGuid():N}"[..12], "ABTCSA0001", ct, nationality: "JAM");
        var refused = await SubmitAsync(home, "TT", "TT-PRECLEARANCE", priority: false, ct);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains("first-approval-required", await refused.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);

        // The attestation endpoints are gone.
        Assert.Equal(HttpStatusCode.NotFound, (await home.GetAsync("/api/traveller/home-attestations", ct)).StatusCode);
        var jmSupervisor = await TravellerFlow.SignedInAsync(stack, "JM", "supervisor@jm.vnti.test");
        Assert.Equal(HttpStatusCode.NotFound, (await jmSupervisor.GetAsync("/api/countries/JM/home-attestations", ct)).StatusCode);
    }

    [Fact]
    public async Task Lanes_only_country_fast_track_employer_change_wallet_reset_reminder_and_renewal()
    {
        await using var stack = await PilotStack.StartAsync(postgres, (country, builder) =>
        {
            // ADR-061 (A257): the test traveller declared a visit, so is partially verified; these countries give such travellers lanes.
            builder.UseSetting("Node:Programme:PartiallyVerified:FastTrack", "true");
            if (country == "TT")
            {
                builder.UseSetting("Node:Programme:Participation", "lanesOnly");
            }
            else
            {
                builder.UseSetting("Node:Programme:FastTrackLanes", Lanes);
            }
        });
        var ct = TestContext.Current.CancellationToken;
        var home = stack.Client("home");
        var sim = stack.Client("simulators");
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");
        await PilotStack.WaitForAsync(
            () => home.GetFromJsonAsync<JsonElement>("/country-profiles", ct),
            p => p.EnumerateArray().Any(c => c.GetProperty("country").GetString() == "TT" && c.GetProperty("participation").GetString() == "lanesOnly"),
            "TT lanes-only profile");

        await PublishAsync(stack, "JM", "JM visit (fast track)", d =>
        {
            d["benefits"] = new JsonObject { ["fastTrackLanes"] = true };
            d["identity"]!["employer"] = true;
        }, ct);

        var email = $"abtc-lanes-{Guid.NewGuid():N}@example.test";
        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, sim, email, ct));
        await TravellerFlow.ActivateProfileAsync(home, "Lina", $"Lane{Guid.NewGuid():N}"[..12], "ABTCJO0001", ct);
        (await home.PutAsJsonAsync("/api/traveller/profile/employer", new { employer = new { organisation = "Synthetic Trading Co", role = "Sales director", country = "JOR" } }, ct)).EnsureSuccessStatusCode();

        // TT provides lanes only and takes no applications.
        var refused = await SubmitAsync(home, "TT", "TT-PRECLEARANCE", priority: false, ct);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains("lanes-only", await refused.Content.ReadAsStringAsync(ct));

        var submitted = await SubmitAsync(home, "JM", "JM-PRECLEARANCE", priority: false, ct);
        Assert.True(submitted.IsSuccessStatusCode, await submitted.Content.ReadAsStringAsync(ct));
        // ADR-074: JM's pre-clearance is free (no country pack, so no home approval fee to charge the visitor).
        var officer = await TravellerFlow.SignedInAsync(stack, "JM", "officer@jm.vnti.test");
        var cases = await PilotStack.WaitForAsync(() => officer.GetFromJsonAsync<JsonElement>("/api/countries/JM/applications?status=UnderReview", ct), q => q.GetArrayLength() == 1, "JM case under review");
        var caseId = cases[0].GetProperty("id").GetGuid();
        var detail = await officer.GetFromJsonAsync<JsonElement>($"/api/countries/JM/applications/{caseId}", ct);
        Assert.Equal("Synthetic Trading Co", detail.GetProperty("package").GetProperty("employer").GetProperty("organisation").GetString());
        (await officer.PostAsync($"/api/countries/JM/applications/{caseId}/claim", null, ct)).EnsureSuccessStatusCode();
        (await officer.PostAsJsonAsync($"/api/countries/JM/applications/{caseId}/decision", new { outcome = "Grant", reasonCode = "criteria-met", reasonText = (string?)null }, ct)).EnsureSuccessStatusCode();
        var drafts = await PilotStack.WaitForAsync(
            async () => (await home.GetFromJsonAsync<JsonElement>("/api/traveller/applications", ct)).EnumerateArray().ToList(),
            d => d.Any(x => x.GetProperty("status").GetString() == "Granted" && x.GetProperty("walletOffer").ValueKind == JsonValueKind.String),
            "JM granted with a wallet offer");
        var granted = drafts.Single(x => x.GetProperty("status").GetString() == "Granted");
        var draftId = granted.GetProperty("id").GetGuid();
        var firstOffer = granted.GetProperty("walletOffer").GetString();

        // Fast track: in the signed credential and on the combined card, with the country's lanes.
        var card = await home.GetFromJsonAsync<JsonElement>("/api/traveller/card", ct);
        var jm = card.GetProperty("destinations").EnumerateArray().Single();
        Assert.True(jm.GetProperty("fastTrack").GetBoolean());
        Assert.Equal(Lanes, jm.GetProperty("fastTrackLanes").GetString());
        Assert.DoesNotContain("ABTCJO0001", card.GetRawText());
        var payload = JsonDocument.Parse(Base64Url(jm.GetProperty("credentialJws").GetString()!.Split('.')[1])).RootElement;
        Assert.True(payload.GetProperty("vnti_authz").GetProperty("fastTrack").GetBoolean());

        // Employer change: JM keeps the new value and an officer reviews it; nothing changes status by itself.
        var changed = await home.PutAsJsonAsync("/api/traveller/profile/employer", new { employer = new { organisation = "Another Synthetic Co", role = "Partner", country = "JOR" } }, ct);
        Assert.Equal(["JM"], (await changed.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("informed").EnumerateArray().Select(e => e.GetString()).ToArray());
        detail = await PilotStack.WaitForAsync(
            () => officer.GetFromJsonAsync<JsonElement>($"/api/countries/JM/applications/{caseId}", ct),
            d => d.GetProperty("summary").GetProperty("openTaskStep").GetString() == "employer-change",
            "employer change review");
        Assert.Equal("Another Synthetic Co", detail.GetProperty("package").GetProperty("employer").GetProperty("organisation").GetString());
        // ADR-090: the officer compares it with the employer declared before.
        var previous = Assert.Single(detail.GetProperty("previousEmployers").EnumerateArray());
        Assert.Equal("Synthetic Trading Co", previous.GetProperty("employer").GetProperty("organisation").GetString());
        Assert.Equal("Sales director", previous.GetProperty("employer").GetProperty("role").GetString());
        Assert.Equal(["Active"], detail.GetProperty("authorisationHistory").EnumerateArray().Select(e => e.GetProperty("status").GetString()!).ToArray());
        // ADR-085: no action on a case nobody claimed, whatever the role.
        var unclaimed = await officer.PostAsJsonAsync($"/api/countries/JM/applications/{caseId}/employer-review", new { reason = "unclaimed" }, ct);
        Assert.Contains("claim-first", await unclaimed.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
        (await officer.PostAsync($"/api/countries/JM/applications/{caseId}/claim", null, ct)).EnsureSuccessStatusCode();
        (await officer.PostAsJsonAsync($"/api/countries/JM/applications/{caseId}/employer-review", new { reason = "New employer checked (synthetic)." }, ct)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await officer.PostAsJsonAsync($"/api/countries/JM/applications/{caseId}/employer-review", new { reason = "again" }, ct)).StatusCode);

        // Lost device: the old status index is retired and a fresh offer arrives.
        var reset = await home.PostAsync("/api/traveller/wallet/reset", null, ct);
        Assert.Equal(["JM"], (await reset.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("destinations").EnumerateArray().Select(e => e.GetString()).ToArray());
        await PilotStack.WaitForAsync(
            async () => (await home.GetFromJsonAsync<JsonElement>("/api/traveller/applications", ct)).EnumerateArray().Single(x => x.GetProperty("id").GetGuid() == draftId),
            d => d.GetProperty("walletOffer").ValueKind == JsonValueKind.String && d.GetProperty("walletOffer").GetString() != firstOffer,
            "fresh wallet offer");
        Assert.Equal(1L, await ScalarAsync(stack.NodeDatabases["JM"], "SELECT count(*) FROM retired_status_index", ct));

        // Expiry reminder: once the authorisation is inside the reminder window, the home job tells the traveller once.
        await ScalarAsync(stack.VaultDatabase, $"UPDATE destination_draft SET valid_until = now() + interval '30 days' WHERE id = '{draftId}' RETURNING 1", ct);
        var worker = stack.Home.Services.GetRequiredService<HomeJobsWorker>();
        await worker.RunOnceAsync(ct);
        await worker.RunOnceAsync(ct);
        var reminders = await PilotStack.WaitForAsync(
            async () => (await sim.GetFromJsonAsync<JsonElement>($"/notifications/v1/messages?to={Uri.EscapeDataString(email)}", ct)).EnumerateArray().Where(m => m.GetProperty("subject").GetString() == "Your authorisation expires soon").ToList(),
            m => m.Count >= 1,
            "expiry reminder");
        Assert.Single(reminders);

        // One-step renewal: a new application with the same answers; the destination decides again. ADR-086: after a new identity check.
        await TravellerFlow.CheckIdentityAgainAsync(home, () => home.PostAsJsonAsync($"/api/traveller/applications/{draftId}/renew", new { consentGiven = true }, ct), ct);
        var renewed = await home.PostAsJsonAsync($"/api/traveller/applications/{draftId}/renew", new { consentGiven = true }, ct);
        Assert.True(renewed.IsSuccessStatusCode, await renewed.Content.ReadAsStringAsync(ct));
        Assert.Equal(HttpStatusCode.Conflict, (await home.PostAsJsonAsync($"/api/traveller/applications/{draftId}/renew", new { consentGiven = true }, ct)).StatusCode);
        var renewal = await PilotStack.WaitForAsync(
            async () => (await home.GetFromJsonAsync<JsonElement>("/api/traveller/applications", ct)).EnumerateArray().Where(x => x.GetProperty("renewsDraftId").ValueKind == JsonValueKind.String).ToList(),
            // ADR-074: JM charges no destination fee, so the renewal goes straight to its assessment (the home fee is paid
            // to the home approval, which this stack does not seed).
            d => d.Count == 1 && d[0].GetProperty("status").GetString() is "InAssessment" or "UnderReview" or "Granted",
            "renewal in assessment");
        Assert.Equal(draftId, renewal[0].GetProperty("renewsDraftId").GetGuid());

        // ADR-097: officers see and filter new applications and renewals; the renewal's page names the approval before it.
        var reader = await TravellerFlow.SignedInAsync(stack, "JM", "officer@jm.vnti.test");
        var newOnes = await reader.GetFromJsonAsync<JsonElement>("/api/countries/JM/applications?type=new", ct);
        Assert.NotEmpty(newOnes.EnumerateArray());
        Assert.All(newOnes.EnumerateArray(), a => Assert.False(a.GetProperty("renewal").GetBoolean()));
        var again = Assert.Single((await reader.GetFromJsonAsync<JsonElement>("/api/countries/JM/applications?type=renewal", ct)).EnumerateArray());
        Assert.True(again.GetProperty("renewal").GetBoolean());
        var earlier = (await reader.GetFromJsonAsync<JsonElement>($"/api/countries/JM/applications/{again.GetProperty("id").GetGuid()}", ct)).GetProperty("earlierApproval");
        Assert.Contains(newOnes.EnumerateArray(), a => a.GetProperty("id").GetGuid() == earlier.GetProperty("applicationId").GetGuid());
        Assert.False(string.IsNullOrEmpty(earlier.GetProperty("authorisationNumber").GetString()));
        Assert.Equal(HttpStatusCode.BadRequest, (await reader.GetAsync("/api/countries/JM/applications?type=other", ct)).StatusCode);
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
        (await supervisor.PostAsJsonAsync($"/api/countries/{country}/products/{draftId}/publish", new { changeNote = "Integration test change" }, ct)).EnsureSuccessStatusCode();
        var second = await TravellerFlow.SignedInAsync(stack, country, $"supervisor2@{lower}.vnti.test");
        (await second.PostAsync($"/api/countries/{country}/products/{draftId}/approve", null, ct)).EnsureSuccessStatusCode();
        var home = stack.Client("home");
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.EnumerateArray().Any(p => p.GetProperty("name").GetString() == name), $"{name} in catalogue");
    }

    private static Task<HttpResponseMessage> SubmitAsync(HttpClient home, string destination, string product, bool priority, CancellationToken ct) =>
        home.PostAsJsonAsync("/api/traveller/submissions", new
        {
            consentGiven = true,
            items = new[] { new { destination, productCode = product, expedited = false, priority, answers = TravellerFlow.Answers } },
        }, ct);

    private static async Task<object?> ScalarAsync(string connectionString, string sql, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand(sql, connection);
        return await command.ExecuteScalarAsync(ct);
    }

    private static string Base64Url(string value)
    {
        var padded = value.Replace('-', '+').Replace('_', '/');
        padded += new string('=', (4 - (padded.Length % 4)) % 4);
        return Encoding.UTF8.GetString(Convert.FromBase64String(padded));
    }
}
