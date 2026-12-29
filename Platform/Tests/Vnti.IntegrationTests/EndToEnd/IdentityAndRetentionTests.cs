using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Vnti.Api.Common;
using Vnti.Infra.Services.Applications;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// Name variants in several scripts and several document types (FR-ID-005, FR-ID-006) reach only the
/// destinations whose product asks for them; cases are always kept (ADR-089). A deployment that sets a period has the case
/// content removed after it, unless a legal hold is in place (FR-AUD-004).
/// </summary>
public sealed class IdentityAndRetentionTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Names_and_documents_go_where_asked_and_case_content_follows_retention()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var home = stack.Client("home-tt"); // ADR-051: a visitor hosted by TT, which decides first
        var sim = stack.Client("simulators");
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");
        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, sim, $"names-{Guid.NewGuid():N}@example.test", ct));
        await TravellerFlow.ActivateProfileAsync(home, "Omar", $"Hassan{Guid.NewGuid():N}"[..12], $"NM{Random.Shared.Next(1000000, 9999999)}", ct);

        // Name variants: the text must be in the script it claims.
        var wrong = await home.PutAsJsonAsync("/api/traveller/profile/names", new[] { new { script = "Arab", purpose = "native", givenNames = "Omar", surname = "Hassan", transliterationScheme = (string?)null } }, ct);
        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        (await home.PutAsJsonAsync("/api/traveller/profile/names", new object[]
        {
            new { script = "Arab", purpose = "native", givenNames = "عُمَر", surname = "حسن", transliterationScheme = "ICAO Doc 9303" },
            new { script = "Latn", purpose = "previous", givenNames = "Omar", surname = "Al-Hassan", transliterationScheme = (string?)null },
        }, ct)).EnsureSuccessStatusCode();

        // A residence permit sits beside the passport; it does not replace it.
        Assert.Equal(HttpStatusCode.BadRequest, (await home.PostAsJsonAsync("/api/traveller/profile/documents", new { documentType = "XX", issuingCountry = "TTO", number = "RP1", expiresOn = "2030-01-01" }, ct)).StatusCode);
        (await home.PostAsJsonAsync("/api/traveller/profile/documents", new { documentType = "RP", issuingCountry = "TTO", number = $"RP{Random.Shared.Next(1000000, 9999999)}", expiresOn = "2030-01-01" }, ct)).EnsureSuccessStatusCode();
        var profile = await home.GetFromJsonAsync<JsonElement>("/api/traveller/profile", ct);
        Assert.Equal(2, profile.GetProperty("documents").EnumerateArray().Count(d => d.GetProperty("status").GetString() == "Active"));
        Assert.Equal(2, profile.GetProperty("names").GetArrayLength());

        // ADR-063 (walkthrough item 11): the Arabic name is on JM's watchlist; the passport name is not.
        (await sim.PostAsJsonAsync("/screening/v1/watchlist", new { surname = "حسن" }, ct)).EnsureSuccessStatusCode();
        await TravellerFlow.ApplyAndPayAsync(home, sim, ["JM", "TT"], ct);
        await TravellerFlow.WaitForStatusAsync(home, "TT", "Granted", ct);

        // JM asks for the Arabic name only; TT asks for the residence permit only.
        var jmOfficer = await TravellerFlow.SignedInAsync(stack, "JM", "officer@jm.vnti.test");
        var jmCase = (await PilotStack.WaitForAsync(() => jmOfficer.GetFromJsonAsync<JsonElement>("/api/countries/JM/applications?status=UnderReview", ct), q => q.GetArrayLength() == 1, "JM queue"))[0].GetProperty("id").GetGuid();
        var jmPackage = (await jmOfficer.GetFromJsonAsync<JsonElement>($"/api/countries/JM/applications/{jmCase}", ct)).GetProperty("package");
        var jmNames = jmPackage.GetProperty("applicant").GetProperty("names");
        Assert.Equal("حسن", jmNames.EnumerateArray().Single().GetProperty("surname").GetString());
        Assert.Equal(JsonValueKind.Null, jmPackage.GetProperty("supportingDocuments").ValueKind);
        Assert.Contains("applicant.names", jmPackage.GetProperty("disclosedFields").EnumerateArray().Select(f => f.GetString()));
        // Every name JM received is screened, and the hit names the variant that matched.
        var jmHits = (await jmOfficer.GetFromJsonAsync<JsonElement>($"/api/countries/JM/applications/{jmCase}", ct)).GetProperty("screeningHits");
        Assert.Equal("native:Arab", Assert.Single(jmHits.EnumerateArray()).GetProperty("matchedName").GetString());

        var ttSupervisor = await TravellerFlow.SignedInAsync(stack, "TT", "supervisor@tt.vnti.test");
        var ttCase = (await ttSupervisor.GetFromJsonAsync<JsonElement>("/api/countries/TT/applications", ct))[0].GetProperty("id").GetGuid();
        var ttPackage = (await ttSupervisor.GetFromJsonAsync<JsonElement>($"/api/countries/TT/applications/{ttCase}", ct)).GetProperty("package");
        Assert.Equal("RP", ttPackage.GetProperty("supportingDocuments")[0].GetProperty("documentType").GetString());
        Assert.Equal(JsonValueKind.Null, ttPackage.GetProperty("applicant").GetProperty("names").ValueKind);

        // Retention: without a period the TT case stays, whatever its age. With one, a legal hold keeps it; lifting the hold lets it go.
        var policy = await ttSupervisor.GetFromJsonAsync<JsonElement>("/api/countries/TT/retention", ct);
        Assert.All(policy.GetProperty("categories").EnumerateArray(), c => Assert.Equal(JsonValueKind.Null, c.GetProperty("days").ValueKind));
        Assert.Equal(HttpStatusCode.BadRequest, (await ttSupervisor.PostAsJsonAsync($"/api/countries/TT/applications/{ttCase}/legal-hold", new { hold = true, reason = "" }, ct)).StatusCode);
        await ExecuteAsync(stack, "TT", $"SET session_replication_role = replica; UPDATE destination_application SET decided_at = now() - interval '800 days' WHERE id = '{ttCase}'; UPDATE authorisation SET valid_until = now() - interval '790 days' WHERE application_id = '{ttCase}'; SET session_replication_role = origin", ct);
        var jobs = stack.Nodes["TT"].Services.GetRequiredService<NodeJobsWorker>();
        await jobs.RunOnceAsync(ct);
        var kept = await ttSupervisor.GetFromJsonAsync<JsonElement>($"/api/countries/TT/applications/{ttCase}", ct);
        Assert.Equal(JsonValueKind.Object, kept.GetProperty("package").ValueKind);

        stack.Nodes["TT"].Services.GetRequiredService<CaseRetentionOptions>().CaseContentDays = 730;
        (await ttSupervisor.PostAsJsonAsync($"/api/countries/TT/applications/{ttCase}/legal-hold", new { hold = true, reason = "Court order 12/2026 (synthetic)" }, ct)).EnsureSuccessStatusCode();
        await jobs.RunOnceAsync(ct);
        var held = await ttSupervisor.GetFromJsonAsync<JsonElement>($"/api/countries/TT/applications/{ttCase}", ct);
        Assert.Equal(JsonValueKind.Object, held.GetProperty("package").ValueKind);
        Assert.True(held.GetProperty("retention").GetProperty("legalHold").GetBoolean());

        (await ttSupervisor.PostAsJsonAsync($"/api/countries/TT/applications/{ttCase}/legal-hold", new { hold = false, reason = "Proceedings closed (synthetic)" }, ct)).EnsureSuccessStatusCode();
        await jobs.RunOnceAsync(ct);
        var redacted = await ttSupervisor.GetFromJsonAsync<JsonElement>($"/api/countries/TT/applications/{ttCase}", ct);
        Assert.Equal(JsonValueKind.Null, redacted.GetProperty("package").ValueKind);
        Assert.NotEqual(JsonValueKind.Null, redacted.GetProperty("retention").GetProperty("contentRedactedAt").ValueKind);
        Assert.Equal("Grant", redacted.GetProperty("decision").GetProperty("outcome").GetString());
        Assert.NotEmpty(redacted.GetProperty("findings").EnumerateArray());
        Assert.DoesNotContain("Hassan", redacted.GetProperty("summary").GetRawText(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Conflict, (await ttSupervisor.PostAsJsonAsync($"/api/countries/TT/applications/{ttCase}/legal-hold", new { hold = true, reason = "Too late" }, ct)).StatusCode);
    }

    private static async Task ExecuteAsync(PilotStack stack, string node, string sql, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(stack.NodeDatabases[node]);
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(ct);
    }
}
