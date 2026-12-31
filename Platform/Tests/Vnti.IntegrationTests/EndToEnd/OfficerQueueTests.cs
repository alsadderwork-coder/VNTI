using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Vnti.Api.Common;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// Officer portal plan items 1 to 8 (BRD-002 section 1): date range checked on the server, exact search audited,
/// quick views, claim next, claim before deciding, supervisor release and reassignment, staff shown by name.
/// Synthetic data only.
/// </summary>
public sealed class OfficerQueueTests(PostgresFixture postgres)
{
    private static readonly string[] HistoryScope = ["application-history"];

    [Fact]
    public async Task The_queue_searches_exactly_and_a_case_must_be_claimed_before_it_is_decided()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var home = stack.Client("home");
        var sim = stack.Client("simulators");
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");
        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, sim, $"queue-{Guid.NewGuid():N}@example.test", ct));
        // A surname the screening simulator flags, so JM's officer decides.
        await TravellerFlow.ActivateProfileAsync(home, "Lena", "Watchlisted", "QUE0000001", ct);
        await TravellerFlow.ApplyAndPayAsync(home, sim, ["JM"], ct);

        var officer = await TravellerFlow.SignedInAsync(stack, "JM", "officer@jm.vnti.test");
        var supervisor = await TravellerFlow.SignedInAsync(stack, "JM", "supervisor@jm.vnti.test");
        var queue = await PilotStack.WaitForAsync(() => officer.GetFromJsonAsync<JsonElement>("/api/countries/JM/applications?status=UnderReview", ct), q => q.GetArrayLength() == 1, "JM queue");
        var id = queue[0].GetProperty("id").GetGuid();
        var number = queue[0].GetProperty("applicationNumber").GetString();

        // ADR-098: the number in the menu for this person; a citizen of another country is a foreign applicant.
        async Task<(int Citizens, int Foreign, bool Late)> WaitingAsync(HttpClient who)
        {
            var waiting = await who.GetFromJsonAsync<JsonElement>("/api/countries/JM/applications/waiting", ct);
            return (waiting.GetProperty("citizens").GetProperty("count").GetInt32(), waiting.GetProperty("foreign").GetProperty("count").GetInt32(), waiting.GetProperty("foreign").GetProperty("late").GetBoolean());
        }

        Assert.Equal((0, 1, false), await WaitingAsync(officer));
        Assert.Equal((0, 1, false), await WaitingAsync(supervisor));

        // Item 1: the range is checked on the server, whatever the page sent.
        var today = DateTime.UtcNow.Date;
        string Day(DateTime d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        foreach (var (query, code) in new[]
        {
            ($"from={Day(today)}&to={Day(today.AddDays(-3))}", "date-range-reversed"),
            ($"from={Day(today)}", "date-range-incomplete"),
            ($"from={Day(today)}&to={Day(today.AddDays(2))}", "date-to-future"),
            ($"from={Day(today.AddDays(-400))}&to={Day(today)}", "date-range-too-long"),
        })
        {
            var refused = await officer.GetAsync($"/api/countries/JM/applications?{query}", ct);
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
            Assert.Contains(code, await refused.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
        }

        var inRange = await officer.GetFromJsonAsync<JsonElement>($"/api/countries/JM/applications?from={Day(today.AddDays(-29))}&to={Day(today)}", ct);
        Assert.Contains(inRange.EnumerateArray(), c => c.GetProperty("id").GetGuid() == id);
        var outOfRange = await officer.GetFromJsonAsync<JsonElement>($"/api/countries/JM/applications?from={Day(today.AddDays(-60))}&to={Day(today.AddDays(-31))}", ct);
        Assert.Equal(0, outOfRange.GetArrayLength());

        // Item 2: exact search by number, passport or name; a part of a value finds nothing.
        async Task<int> Found(string query) => (await officer.GetFromJsonAsync<JsonElement>($"/api/countries/JM/applications?{query}", ct)).GetArrayLength();
        Assert.Equal(1, await Found($"number={number}"));
        Assert.Equal(1, await Found("passport=QUE0000001"));
        Assert.Equal(0, await Found("passport=QUE00000"));
        Assert.Equal(1, await Found("name=lena%20watchlisted"));
        Assert.Equal(1, await Found("name=WATCHLISTED"));
        Assert.Equal(0, await Found("name=Watch"));
        var bad = await officer.GetAsync("/api/countries/JM/applications?sort=applicantName", ct);
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.Equal(1, await Found("sort=risk&dir=desc&view=unclaimed"));

        // Every search is in the audit trail; the passport number never in clear.
        var audit = await supervisor.GetFromJsonAsync<JsonElement>("/api/countries/JM/audit/entries?action=applications.searched", ct);
        Assert.True(audit.GetArrayLength() >= 5);
        Assert.DoesNotContain(audit.EnumerateArray(), e => e.GetProperty("reason").GetString()!.Contains("QUE0000001", StringComparison.Ordinal));
        Assert.Equal("officer@jm.vnti.test", audit[0].GetProperty("actor").GetProperty("email").GetString());

        // Item 6: no decision on an unclaimed case.
        var unclaimed = await officer.PostAsJsonAsync($"/api/countries/JM/applications/{id}/decision", new { outcome = "Grant", reasonCode = "criteria-met" }, ct);
        Assert.Equal(HttpStatusCode.Conflict, unclaimed.StatusCode);
        Assert.Contains("claim-first", await unclaimed.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);

        // Item 3: claim next gives the top case; nothing is left for a second press.
        async Task<bool> ClaimableAsync(HttpClient who) => (await who.GetFromJsonAsync<JsonElement>("/api/countries/JM/applications/claim-next", ct)).GetProperty("available").GetBoolean();
        Assert.True(await ClaimableAsync(officer));
        var next = await officer.PostAsync("/api/countries/JM/applications/claim-next", null, ct);
        Assert.False(await ClaimableAsync(officer));
        Assert.Equal(id, (await next.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("applicationId").GetGuid());
        Assert.Equal(HttpStatusCode.NoContent, (await supervisor.PostAsync("/api/countries/JM/applications/claim-next", null, ct)).StatusCode);
        Assert.Equal((0, 1, false), await WaitingAsync(officer));
        Assert.Equal((0, 0, false), await WaitingAsync(supervisor)); // a colleague holds it

        // ADR-098: the time to decide is over: the number turns red, the supervisors are told once, nothing is decided.
        await using (var connection = new NpgsqlConnection(stack.NodeDatabases["JM"]))
        {
            await connection.OpenAsync(ct);
            await using var late = new NpgsqlCommand("UPDATE destination_application SET decision_due_at = now() - interval '1 minute', decision_warn_at = now() - interval '1 hour'", connection);
            Assert.Equal(1, await late.ExecuteNonQueryAsync(ct));
        }

        Assert.Equal((0, 1, true), await WaitingAsync(officer));
        var jobs = stack.Nodes["JM"].Services.GetRequiredService<NodeJobsWorker>();
        await jobs.RunOnceAsync(ct);
        await jobs.RunOnceAsync(ct);
        var told = (await supervisor.GetFromJsonAsync<JsonElement>("/api/countries/JM/staff-notifications", ct)).ToString();
        Assert.Equal(2, told.Split("decision-late").Length);
        Assert.DoesNotContain("decision-late", (await officer.GetFromJsonAsync<JsonElement>("/api/countries/JM/staff-notifications", ct)).ToString(), StringComparison.Ordinal);

        // ADR-098: the small picture of a file on the case page.
        var photo = (await officer.GetFromJsonAsync<JsonElement>($"/api/countries/JM/applications/{id}", ct)).GetProperty("photos")[0].GetProperty("id").GetGuid();
        var picture = await officer.GetAsync($"/api/countries/JM/applications/{id}/attachments/{photo}/picture", ct);
        Assert.True(picture.StatusCode is HttpStatusCode.OK or HttpStatusCode.NotFound, picture.StatusCode.ToString());
        Assert.Equal(HttpStatusCode.NotFound, (await officer.GetAsync($"/api/countries/JM/applications/{id}/attachments/{Guid.NewGuid()}/picture", ct)).StatusCode);

        var mine = await officer.GetFromJsonAsync<JsonElement>("/api/countries/JM/applications?view=mine", ct);
        var claimant = Assert.Single(mine.EnumerateArray()).GetProperty("claimant");
        // Item 8: the claimant by name and email, not by account id.
        Assert.Equal("officer@jm.vnti.test", claimant.GetProperty("email").GetString());
        Assert.NotEqual(claimant.GetProperty("id").GetString(), claimant.GetProperty("name").GetString());

        // Item 7: a supervisor releases another person's claim only with a reason, then gives the case back by name.
        var noReason = await supervisor.PostAsJsonAsync($"/api/countries/JM/applications/{id}/release", new { reason = "" }, ct);
        Assert.Equal(HttpStatusCode.BadRequest, noReason.StatusCode);
        (await supervisor.PostAsJsonAsync($"/api/countries/JM/applications/{id}/release", new { reason = "Officer on leave (synthetic)." }, ct)).EnsureSuccessStatusCode();
        Assert.Equal(1, (await officer.GetFromJsonAsync<JsonElement>("/api/countries/JM/applications?view=unclaimed", ct)).GetArrayLength());
        var officerId = (await officer.GetFromJsonAsync<JsonElement>("/api/countries/JM/me", ct)).GetProperty("id").GetGuid();
        (await supervisor.PostAsJsonAsync($"/api/countries/JM/applications/{id}/reassign", new { accountId = officerId, reason = "Back from leave (synthetic)." }, ct)).EnsureSuccessStatusCode();
        // The supervisor's list of people who may take the task names the officer.
        var assignees = await supervisor.GetFromJsonAsync<JsonElement>($"/api/countries/JM/applications/{id}/assignees", ct);
        Assert.Contains(assignees.EnumerateArray(), a => a.GetProperty("email").GetString() == "officer@jm.vnti.test");
        Assert.Equal(HttpStatusCode.Forbidden, (await officer.GetAsync($"/api/countries/JM/applications/{id}/assignees", ct)).StatusCode);
        var officerCannotReassign = await officer.PostAsJsonAsync($"/api/countries/JM/applications/{id}/reassign", new { accountId = officerId, reason = "x" }, ct);
        Assert.Equal(HttpStatusCode.Forbidden, officerCannotReassign.StatusCode);

        // Item 12: findings carry the rule kind so the portal can name them in plain language.
        var findings = (await officer.GetFromJsonAsync<JsonElement>($"/api/countries/JM/applications/{id}", ct)).GetProperty("findings");
        Assert.All(findings.EnumerateArray(), f => Assert.False(string.IsNullOrEmpty(f.GetProperty("kind").GetString())));

        // OP item 19: TT has never seen this traveller, so it answers "no record" at once, signed, without a person deciding.
        (await officer.PostAsJsonAsync("/api/countries/JM/cross-border-requests", new
        {
            applicationNumber = number,
            providerCountry = "TT",
            purpose = "Earlier travel to TT (synthetic)",
            legalBasisCode = "border-security",
            scope = HistoryScope,
        }, ct)).EnsureSuccessStatusCode();
        var noRecord = await PilotStack.WaitForAsync(
            () => officer.GetFromJsonAsync<JsonElement>($"/api/countries/JM/cross-border-requests/outgoing?application={number}", ct),
            r => r.GetArrayLength() == 1 && r[0].GetProperty("status").GetString() != "Pending", "TT answer");
        Assert.Equal("NoRecord", noRecord[0].GetProperty("status").GetString());

        // The claimant decides.
        (await officer.PostAsJsonAsync($"/api/countries/JM/applications/{id}/decision", new { outcome = "Grant", reasonCode = "criteria-met" }, ct)).EnsureSuccessStatusCode();
        var detail = await officer.GetFromJsonAsync<JsonElement>($"/api/countries/JM/applications/{id}", ct);
        var decidedBy = detail.GetProperty("decision").GetProperty("decidedBy").GetString()!;
        Assert.Equal("officer@jm.vnti.test", detail.GetProperty("staff").GetProperty(decidedBy).GetProperty("email").GetString());
    }
}
