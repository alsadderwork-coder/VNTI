using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Vnti.Api.Common;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// Name variants in several scripts and several document types (FR-ID-005, FR-ID-006) reach only the
/// destinations whose product asks for them; a destination's retention policy removes case content
/// after its period unless a legal hold is in place (FR-AUD-004).
/// </summary>
public sealed class IdentityAndRetentionTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Names_and_documents_go_where_asked_and_case_content_follows_retention()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var hub = stack.Client("hub");
        var sim = stack.Client("simulators");
        await PilotStack.WaitForAsync(() => hub.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");
        PilotStack.UseToken(hub, await TravellerFlow.RegisterAndSignInAsync(hub, sim, $"names-{Guid.NewGuid():N}@example.test", ct));
        await TravellerFlow.ActivateProfileAsync(hub, "Omar", $"Hassan{Guid.NewGuid():N}"[..12], $"NM{Random.Shared.Next(1000000, 9999999)}", ct);

        // Name variants: the text must be in the script it claims.
        var wrong = await hub.PutAsJsonAsync("/api/traveller/profile/names", new[] { new { script = "Arab", purpose = "native", givenNames = "Omar", surname = "Hassan", transliterationScheme = (string?)null } }, ct);
        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        (await hub.PutAsJsonAsync("/api/traveller/profile/names", new object[]
        {
            new { script = "Arab", purpose = "native", givenNames = "عُمَر", surname = "حسن", transliterationScheme = "ICAO Doc 9303" },
            new { script = "Latn", purpose = "previous", givenNames = "Omar", surname = "Al-Hassan", transliterationScheme = (string?)null },
        }, ct)).EnsureSuccessStatusCode();

        // A residence permit sits beside the passport; it does not replace it.
        Assert.Equal(HttpStatusCode.BadRequest, (await hub.PostAsJsonAsync("/api/traveller/profile/documents", new { documentType = "XX", issuingCountry = "ARE", number = "RP1", expiresOn = "2030-01-01" }, ct)).StatusCode);
        (await hub.PostAsJsonAsync("/api/traveller/profile/documents", new { documentType = "RP", issuingCountry = "ARE", number = $"RP{Random.Shared.Next(1000000, 9999999)}", expiresOn = "2030-01-01" }, ct)).EnsureSuccessStatusCode();
        var profile = await hub.GetFromJsonAsync<JsonElement>("/api/traveller/profile", ct);
        Assert.Equal(2, profile.GetProperty("documents").EnumerateArray().Count(d => d.GetProperty("status").GetString() == "Active"));
        Assert.Equal(2, profile.GetProperty("names").GetArrayLength());

        await TravellerFlow.ApplyAndPayAsync(hub, sim, ["SA", "AE"], ct);
        await TravellerFlow.WaitForStatusAsync(hub, "AE", "Granted", ct);

        // SA asks for the Arabic name only; AE asks for the residence permit only.
        var saOfficer = await TravellerFlow.SignedInAsync(stack, "SA", "officer@sa.vnti.test");
        var saCase = (await PilotStack.WaitForAsync(() => saOfficer.GetFromJsonAsync<JsonElement>("/api/countries/SA/applications?status=UnderReview", ct), q => q.GetArrayLength() == 1, "SA queue"))[0].GetProperty("id").GetGuid();
        var saPackage = (await saOfficer.GetFromJsonAsync<JsonElement>($"/api/countries/SA/applications/{saCase}", ct)).GetProperty("package");
        var saNames = saPackage.GetProperty("applicant").GetProperty("names");
        Assert.Equal("حسن", saNames.EnumerateArray().Single().GetProperty("surname").GetString());
        Assert.Equal(JsonValueKind.Null, saPackage.GetProperty("supportingDocuments").ValueKind);
        Assert.Contains("applicant.names", saPackage.GetProperty("disclosedFields").EnumerateArray().Select(f => f.GetString()));

        var aeSupervisor = await TravellerFlow.SignedInAsync(stack, "AE", "supervisor@ae.vnti.test");
        var aeCase = (await aeSupervisor.GetFromJsonAsync<JsonElement>("/api/countries/AE/applications", ct))[0].GetProperty("id").GetGuid();
        var aePackage = (await aeSupervisor.GetFromJsonAsync<JsonElement>($"/api/countries/AE/applications/{aeCase}", ct)).GetProperty("package");
        Assert.Equal("RP", aePackage.GetProperty("supportingDocuments")[0].GetProperty("documentType").GetString());
        Assert.Equal(JsonValueKind.Null, aePackage.GetProperty("applicant").GetProperty("names").ValueKind);

        // Retention: the AE case is aged past its period. A legal hold keeps it; lifting the hold lets it go.
        var policy = await aeSupervisor.GetFromJsonAsync<JsonElement>("/api/countries/AE/retention", ct);
        Assert.Equal(2, policy.GetProperty("categories").GetArrayLength());
        Assert.Equal(HttpStatusCode.BadRequest, (await aeSupervisor.PostAsJsonAsync($"/api/countries/AE/applications/{aeCase}/legal-hold", new { hold = true, reason = "" }, ct)).StatusCode);
        (await aeSupervisor.PostAsJsonAsync($"/api/countries/AE/applications/{aeCase}/legal-hold", new { hold = true, reason = "Court order 12/2026 (synthetic)" }, ct)).EnsureSuccessStatusCode();
        await ExecuteAsync(stack, "AE", $"SET session_replication_role = replica; UPDATE destination_application SET decided_at = now() - interval '800 days' WHERE id = '{aeCase}'; UPDATE authorisation SET valid_until = now() - interval '790 days' WHERE application_id = '{aeCase}'; SET session_replication_role = origin", ct);
        var jobs = stack.Nodes["AE"].Services.GetRequiredService<NodeJobsWorker>();
        await jobs.RunOnceAsync(ct);
        var held = await aeSupervisor.GetFromJsonAsync<JsonElement>($"/api/countries/AE/applications/{aeCase}", ct);
        Assert.Equal(JsonValueKind.Object, held.GetProperty("package").ValueKind);
        Assert.True(held.GetProperty("retention").GetProperty("legalHold").GetBoolean());

        (await aeSupervisor.PostAsJsonAsync($"/api/countries/AE/applications/{aeCase}/legal-hold", new { hold = false, reason = "Proceedings closed (synthetic)" }, ct)).EnsureSuccessStatusCode();
        await jobs.RunOnceAsync(ct);
        var redacted = await aeSupervisor.GetFromJsonAsync<JsonElement>($"/api/countries/AE/applications/{aeCase}", ct);
        Assert.Equal(JsonValueKind.Null, redacted.GetProperty("package").ValueKind);
        Assert.NotEqual(JsonValueKind.Null, redacted.GetProperty("retention").GetProperty("contentRedactedAt").ValueKind);
        Assert.Equal("Grant", redacted.GetProperty("decision").GetProperty("outcome").GetString());
        Assert.NotEmpty(redacted.GetProperty("findings").EnumerateArray());
        Assert.DoesNotContain("Hassan", redacted.GetProperty("summary").GetRawText(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Conflict, (await aeSupervisor.PostAsJsonAsync($"/api/countries/AE/applications/{aeCase}/legal-hold", new { hold = true, reason = "Too late" }, ct)).StatusCode);
    }

    private static async Task ExecuteAsync(PilotStack stack, string node, string sql, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(stack.NodeDatabases[node]);
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(ct);
    }
}
