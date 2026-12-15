using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// Identity continuity (FR-ID-011, ADR-030): a renewed passport that the home country's provider links to the previous
/// holder resolves on its own; a name change without a verified chip, and a renewal the provider does not link, go to
/// a reviewer of the home service and hold the profile until decided. No face gallery.
/// </summary>
public sealed class IdentityContinuityTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Renewals_resolve_automatically_and_ambiguous_changes_go_to_review()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var home = stack.Client("home");
        var sim = stack.Client("simulators");
        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, sim, $"continuity-{Guid.NewGuid():N}@example.test", ct));
        var face = $"face-{Guid.NewGuid():N}";
        var surname = $"Cont{Guid.NewGuid():N}"[..12];
        (await home.PutAsJsonAsync("/api/traveller/profile/personal", new { declaresLatestVisit = true, givenNames = "Maha", surname, dateOfBirth = "1990-05-05", nationality = "JOR" }, ct)).EnsureSuccessStatusCode();
        await AddPassportAsync(home, ct);
        await VerifyAsync(home, face, ct);
        Assert.Equal("Active", await StatusAsync(home, ct));

        // Renewal the home country links to the previous holder: resolved, profile stays active.
        await AddPassportAsync(home, ct);
        await VerifyAsync(home, face, ct);
        Assert.Equal("Active", await StatusAsync(home, ct));
        var cases = await home.GetFromJsonAsync<JsonElement>("/api/traveller/profile/continuity", ct);
        Assert.Equal(("Renewal", "Resolved"), (cases[0].GetProperty("change").GetString(), cases[0].GetProperty("status").GetString()));

        // A change cannot be asked for against a passport that was already verified, and asking for no change is refused.
        Assert.Equal(HttpStatusCode.Conflict, (await RequestChangeAsync(home, "Maha", "Newname", ct)).StatusCode);
        await AddPassportAsync(home, ct);
        Assert.Equal(HttpStatusCode.BadRequest, (await RequestChangeAsync(home, "Maha", surname, ct)).StatusCode);

        // Name change on a passport whose chip passes Passive Authentication: resolved automatically.
        (await RequestChangeAsync(home, "Maha", "Married", ct)).EnsureSuccessStatusCode();
        await VerifyAsync(home, face, ct);
        Assert.Equal("Active", await StatusAsync(home, ct));
        Assert.Equal("MARRIED", (await home.GetFromJsonAsync<JsonElement>("/api/traveller/profile", ct)).GetProperty("personal").GetProperty("surname").GetString());

        // Name change on a passport without a chip: a reviewer decides, and the profile is on hold meanwhile.
        await AddPassportAsync(home, ct, "NOCHIP");
        (await RequestChangeAsync(home, "Maha", "Newname", ct)).EnsureSuccessStatusCode();
        await VerifyAsync(home, face, ct);
        Assert.Equal("ContinuityReview", await StatusAsync(home, ct));
        Assert.Equal(HttpStatusCode.Conflict, (await home.PostAsJsonAsync("/api/traveller/profile/verify-identity", new { faceToken = face }, ct)).StatusCode);

        var reviewer = stack.Client("home");
        PilotStack.UseToken(reviewer, await PilotStack.SignInAsync(reviewer, "/auth/v1/platform/login", "reviewer@platform.vnti.test", PilotStack.Password));
        var open = (await reviewer.GetFromJsonAsync<JsonElement>("/api/platform/continuity", ct)).EnumerateArray().Single(c => c.GetProperty("current").GetProperty("surname").GetString() == "MARRIED");
        Assert.Equal("Name", open.GetProperty("change").GetString());
        Assert.Equal("NEWNAME", open.GetProperty("proposed").GetProperty("surname").GetString());
        Assert.Contains(open.GetProperty("findings").EnumerateArray(), f => f.GetString() == "home country links the new passport to the previous holder: yes");
        (await reviewer.PostAsJsonAsync($"/api/platform/continuity/{open.GetProperty("id").GetGuid()}/decide", new { approve = true, note = "Marriage certificate seen" }, ct)).EnsureSuccessStatusCode();
        var profile = await home.GetFromJsonAsync<JsonElement>("/api/traveller/profile", ct);
        Assert.Equal("Active", profile.GetProperty("status").GetString());
        Assert.Equal("NEWNAME", profile.GetProperty("personal").GetProperty("surname").GetString());

        // Renewal the home country does not link to the previous holder (simulator: "otherperson"): review, then rejected.
        await AddPassportAsync(home, ct);
        await VerifyAsync(home, $"face-otherperson-{Guid.NewGuid():N}", ct);
        Assert.Equal("ContinuityReview", await StatusAsync(home, ct));
        var mismatch = (await reviewer.GetFromJsonAsync<JsonElement>("/api/platform/continuity", ct)).EnumerateArray().Single(c => c.GetProperty("current").GetProperty("surname").GetString() == "NEWNAME" && c.GetProperty("change").GetString() == "Renewal");
        Assert.Contains(mismatch.GetProperty("findings").EnumerateArray(), f => f.GetString() == "home country links the new passport to the previous holder: no");
        (await reviewer.PostAsJsonAsync($"/api/platform/continuity/{mismatch.GetProperty("id").GetGuid()}/decide", new { approve = false, note = "Face does not match the profile" }, ct)).EnsureSuccessStatusCode();
        Assert.Equal("CorrectionRequired", await StatusAsync(home, ct));
        Assert.Equal(HttpStatusCode.Conflict, (await reviewer.PostAsJsonAsync($"/api/platform/continuity/{mismatch.GetProperty("id").GetGuid()}/decide", new { approve = true, note = "again" }, ct)).StatusCode);
    }

    private static async Task AddPassportAsync(HttpClient home, CancellationToken ct, string prefix = "CT") =>
        (await home.PostAsJsonAsync("/api/traveller/profile/documents", new { documentType = "P", issuingCountry = "JOR", number = $"{prefix}{Random.Shared.Next(1000000, 9999999)}", expiresOn = "2035-01-01" }, ct)).EnsureSuccessStatusCode();

    private static async Task VerifyAsync(HttpClient home, string face, CancellationToken ct)
    {
        var response = await home.PostAsJsonAsync("/api/traveller/profile/verify-identity", new { faceToken = face }, ct);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(ct));
    }

    private static Task<HttpResponseMessage> RequestChangeAsync(HttpClient home, string givenNames, string surname, CancellationToken ct) =>
        home.PostAsJsonAsync("/api/traveller/profile/continuity", new { givenNames, surname, nationality = "JOR", reason = "Name changed by marriage" }, ct);

    private static async Task<string> StatusAsync(HttpClient home, CancellationToken ct) =>
        (await home.GetFromJsonAsync<JsonElement>("/api/traveller/profile", ct)).GetProperty("status").GetString()!;
}
