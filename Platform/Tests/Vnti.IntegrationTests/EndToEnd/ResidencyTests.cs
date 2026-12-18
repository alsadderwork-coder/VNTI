using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// ADR-061: a citizen of a country that is not a member who lives in a member country declares the residence permit;
/// the home service checks it against that country's register (simulator), the traveller counts as verified, the
/// residency country decides first and its approval ends with the permit. Synthetic data only.
/// </summary>
public sealed class ResidencyTests(PostgresFixture postgres)
{
    [Fact]
    public async Task A_resident_is_checked_against_the_register_verified_and_approved_no_longer_than_the_permit()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var tt = stack.Client("home-tt");
        var sim = stack.Client("simulators");
        await PilotStack.WaitForAsync(() => tt.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");

        // TT's register (simulator) holds a synthetic permit that ends in 40 days.
        var surname = $"Resident{Random.Shared.Next(1000, 9999)}";
        var permit = $"TT-RP-T{Random.Shared.Next(100000, 999999)}";
        var permitEnd = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(40);
        var added = await sim.PostAsync("/residence/tt", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["number"] = permit, ["surname"] = surname, ["given"] = "Lina", ["nationality"] = "SYR", ["dob"] = "1993-03-17", ["until"] = permitEnd.ToString("yyyy-MM-dd"),
        }), ct);
        Assert.True(added.StatusCode is HttpStatusCode.Redirect or HttpStatusCode.OK or HttpStatusCode.Found, added.StatusCode.ToString());

        PilotStack.UseToken(tt, await TravellerFlow.RegisterAndSignInAsync(tt, sim, $"resident-{Guid.NewGuid():N}@example.test", ct));
        object Details(string number, string name) => new { residencePermitNumber = number, givenNames = "Lina", surname = name, dateOfBirth = "1993-03-17", nationality = "SYR" };

        // Unknown, mismatched and expired permits are refused with the register's reason.
        Assert.Contains("no residence permit", await RefusedAsync(tt, Details("TT-RP-NONE", surname), ct), StringComparison.Ordinal);
        Assert.Contains("does not match", await RefusedAsync(tt, Details(permit, "Someoneelse"), ct), StringComparison.Ordinal);
        Assert.Contains("expired", await RefusedAsync(tt, Details("TT-RP-EXP", "Khatibeh"), ct), StringComparison.Ordinal);

        (await tt.PutAsJsonAsync("/api/traveller/profile/personal", Details(permit, surname), ct)).EnsureSuccessStatusCode();
        var passport = $"RS{Random.Shared.Next(1000000, 9999999)}";
        (await tt.PostAsJsonAsync("/api/traveller/profile/documents", new { documentType = "P", issuingCountry = "SYR", number = passport, expiresOn = "2034-01-01" }, ct)).EnsureSuccessStatusCode();
        (await tt.PostAsJsonAsync("/api/traveller/profile/verify-identity", new { faceToken = $"face-{Guid.NewGuid():N}" }, ct)).EnsureSuccessStatusCode();
        var profile = await tt.GetFromJsonAsync<JsonElement>("/api/traveller/profile", ct);
        Assert.Equal("resident", profile.GetProperty("vettingBasis").GetString());
        Assert.Equal(permitEnd.ToString("yyyy-MM-dd"), profile.GetProperty("residence").GetProperty("validUntil").GetString());
        Assert.DoesNotContain(permit, profile.GetRawText(), StringComparison.Ordinal);
        Assert.Contains(profile.GetProperty("evidence").EnumerateArray(), e => e.GetProperty("kind").GetString() == "ResidencePermit");

        // TT, the residency country, decides first; nothing needs an in-person check.
        var preview = await tt.GetFromJsonAsync<JsonElement>("/api/traveller/submissions/first-approval", ct);
        Assert.Equal("primary", preview.GetProperty("kind").GetString());
        Assert.Empty(preview.GetProperty("needsInPersonCheck").EnumerateArray());
        await TravellerFlow.ApplyAndPayAsync(tt, sim, ["TT"], ct);
        // A Syrian passport has no synthetic CSCA here, so the chip is unverifiable and an officer decides.
        var officer = await TravellerFlow.SignedInAsync(stack, "TT", "officer@tt.vnti.test");
        var cases = await PilotStack.WaitForAsync(() => officer.GetFromJsonAsync<JsonElement>("/api/countries/TT/applications?status=UnderReview", ct), q => q.GetArrayLength() == 1, "TT case under review");
        var caseId = cases[0].GetProperty("id").GetGuid();
        var applicant = (await officer.GetFromJsonAsync<JsonElement>($"/api/countries/TT/applications/{caseId}", ct)).GetProperty("package").GetProperty("applicant");
        Assert.Equal("verified", applicant.GetProperty("verification").GetString());
        Assert.Equal("TT", applicant.GetProperty("residence").GetProperty("country").GetString());
        (await officer.PostAsync($"/api/countries/TT/applications/{caseId}/claim", null, ct)).EnsureSuccessStatusCode();
        (await officer.PostAsJsonAsync($"/api/countries/TT/applications/{caseId}/decision", new { outcome = "Grant", reasonCode = "criteria-met", reasonText = (string?)null }, ct)).EnsureSuccessStatusCode();
        await TravellerFlow.WaitForStatusAsync(tt, "TT", "Granted", ct);

        // Verified, not partially verified; the approval ends on the permit's last day, not after the product's 365 days.
        using var response = await sim.PostAsJsonAsync("/verifier/v1/check", new { clientId = "border-tt", documentNumber = passport, issuingCountry = "SYR" }, ct);
        var check = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.Equal("authorised", check.GetProperty("result").GetString());
        Assert.False(check.GetProperty("partiallyVerified").GetBoolean());
        Assert.Equal(permitEnd, DateOnly.FromDateTime(check.GetProperty("validUntil").GetDateTimeOffset().UtcDateTime));
    }

    private static async Task<string> RefusedAsync(HttpClient home, object details, CancellationToken ct)
    {
        using var response = await home.PutAsJsonAsync("/api/traveller/profile/personal", details, ct);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        return await response.Content.ReadAsStringAsync(ct);
    }
}
