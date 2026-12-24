using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Vnti.Simulation.Api;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// Ahmad 23 December 2026: one passport belongs to one profile of the home country. The same number is refused for the
/// same issuing country and for the same nationality; another nationality may hold the same number. A traveller who goes
/// back before the identity check can correct the expiry date of the passport they typed. Synthetic data only.
/// </summary>
public sealed class RegisteredPassportTests(PostgresFixture postgres)
{
    [Fact]
    public async Task A_registered_passport_is_refused_and_an_own_expiry_date_can_be_corrected()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var sim = stack.Client("simulators");
        var number = $"RG{Random.Shared.Next(1000000, 9999999)}";

        async Task<HttpClient> TravellerAsync(string nationality)
        {
            var client = stack.Client("home");
            PilotStack.UseToken(client, await TravellerFlow.RegisterAndSignInAsync(client, sim, $"reg-{Guid.NewGuid():N}@example.test", ct));
            (await client.PutAsJsonAsync("/api/traveller/profile/personal", new { declaresLatestVisit = true, givenNames = "Rana", surname = $"Reg{Guid.NewGuid():N}"[..12], dateOfBirth = "1991-03-03", nationality }, ct)).EnsureSuccessStatusCode();
            return client;
        }

        Task<HttpResponseMessage> PassportAsync(HttpClient client, string issuing, string expiresOn = "2034-01-01") =>
            client.PostAsJsonAsync("/api/traveller/profile/documents", new { documentType = "P", issuingCountry = issuing, number, expiresOn }, ct);

        async Task RefusedAsync(HttpResponseMessage response)
        {
            var text = await response.Content.ReadAsStringAsync(ct);
            Assert.True(response.StatusCode == HttpStatusCode.Conflict && text.Contains("document-registered", StringComparison.Ordinal) && text.Contains("already registered", StringComparison.Ordinal), text);
        }

        var first = await TravellerAsync("JOR");
        (await PassportAsync(first, "JOR")).EnsureSuccessStatusCode();

        // Going back: the same passport with another expiry date is a correction, the same one again is not added twice.
        (await PassportAsync(first, "JOR", "2035-06-30")).EnsureSuccessStatusCode();
        var profile = await first.GetFromJsonAsync<JsonElement>("/api/traveller/profile", ct);
        var passport = Assert.Single(profile.GetProperty("documents").EnumerateArray());
        Assert.Equal((number, "2035-06-30"), (passport.GetProperty("number").GetString(), passport.GetProperty("expiresOn").GetString()));
        Assert.Equal(HttpStatusCode.Conflict, (await PassportAsync(first, "JOR", "2035-06-30")).StatusCode);

        var second = await TravellerAsync("JOR");
        await RefusedAsync(await PassportAsync(second, "JOR"));
        await RefusedAsync(await PassportAsync(second, "SYR")); // the case that slipped through: same nationality, another issuing country
        Assert.Equal(0, (await second.GetFromJsonAsync<JsonElement>("/api/traveller/profile", ct)).GetProperty("documents").GetArrayLength());

        var british = await TravellerAsync("GBR");
        (await PassportAsync(british, "GBR")).EnsureSuccessStatusCode();

        // After the identity check the passport's data is verified and no longer changed by typing.
        (await first.PostAsJsonAsync("/api/traveller/profile/verify-identity", new { faceToken = $"face-{Guid.NewGuid():N}" }, ct)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await PassportAsync(first, "JOR", "2036-01-01")).StatusCode);
    }

    /// <summary>
    /// Ahmad 24 December 2026: one passport. A mistyped one is corrected or removed until the identity check has passed and
    /// leaves no second passport behind; after that it is only replaced, and the old one stays as history.
    /// </summary>
    [Fact]
    public async Task A_passport_is_corrected_or_removed_until_the_identity_check_and_only_replaced_after()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var sim = stack.Client("simulators");
        var client = stack.Client("home");
        PilotStack.UseToken(client, await TravellerFlow.RegisterAndSignInAsync(client, sim, $"one-{Guid.NewGuid():N}@example.test", ct));
        (await client.PutAsJsonAsync("/api/traveller/profile/personal", new { declaresLatestVisit = true, givenNames = "Rana", surname = $"One{Guid.NewGuid():N}"[..12], dateOfBirth = "1991-03-03", nationality = "GBR" }, ct)).EnsureSuccessStatusCode();
        static string Number(string prefix) => $"{prefix}{Random.Shared.Next(1000000, 9999999)}";

        async Task AddAsync(HttpClient who, string number) =>
            (await who.PostAsJsonAsync("/api/traveller/profile/documents", new { documentType = "P", issuingCountry = "GBR", number, expiresOn = "2034-01-01" }, ct)).EnsureSuccessStatusCode();
        async Task<List<JsonElement>> DocumentsAsync() =>
            [.. (await client.GetFromJsonAsync<JsonElement>("/api/traveller/profile", ct)).GetProperty("documents").EnumerateArray()];
        Task<HttpResponseMessage> VerifyAsync() => client.PostAsJsonAsync("/api/traveller/profile/verify-identity", new { faceToken = $"face-{Guid.NewGuid():N}" }, ct);

        // A mistyped number that failed the check is replaced by the right one; the wrong one is gone.
        var wrong = Number("FAKE");
        await AddAsync(client, wrong);
        (await VerifyAsync()).EnsureSuccessStatusCode();
        var right = Number("OK");
        await AddAsync(client, $"{right[..2]} {right[2..]}");
        var passport = Assert.Single(await DocumentsAsync());
        Assert.Equal((right, "Active"), (passport.GetProperty("number").GetString(), passport.GetProperty("status").GetString()));

        // The number typed by mistake does not block the person who holds that passport.
        var holder = stack.Client("home");
        PilotStack.UseToken(holder, await TravellerFlow.RegisterAndSignInAsync(holder, sim, $"holder-{Guid.NewGuid():N}@example.test", ct));
        await AddAsync(holder, wrong);

        // Removed, then added again. Another traveller cannot remove it.
        var id = passport.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.NotFound, (await holder.DeleteAsync($"/api/traveller/profile/documents/{id}", ct)).StatusCode);
        (await client.DeleteAsync($"/api/traveller/profile/documents/{id}", ct)).EnsureSuccessStatusCode();
        Assert.Empty(await DocumentsAsync());
        Assert.False((await VerifyAsync()).IsSuccessStatusCode);
        await AddAsync(client, right);
        (await VerifyAsync()).EnsureSuccessStatusCode();
        Assert.Equal("Active", (await client.GetFromJsonAsync<JsonElement>("/api/traveller/profile", ct)).GetProperty("status").GetString());

        // Verified: it is not removed, only replaced. A mistyped replacement leaves no trace either.
        id = Assert.Single(await DocumentsAsync()).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Conflict, (await client.DeleteAsync($"/api/traveller/profile/documents/{id}", ct)).StatusCode);
        await AddAsync(client, Number("TY"));
        var renewed = Number("NW");
        await AddAsync(client, renewed);
        var after = await DocumentsAsync();
        Assert.Equal(["Active", "Superseded"], after.Select(d => d.GetProperty("status").GetString()!).Order(StringComparer.Ordinal));
        Assert.Equal(renewed, after.Single(d => d.GetProperty("status").GetString() == "Active").GetProperty("number").GetString());
        Assert.Equal(id, after.Single(d => d.GetProperty("status").GetString() == "Superseded").GetProperty("id").GetGuid());
    }

    [Fact]
    public void A_simulated_portrait_is_the_same_person_each_time()
    {
        Assert.Equal(SyntheticPortrait.Passport("AB1"), SyntheticPortrait.Passport("AB1"));
        Assert.NotEqual(SyntheticPortrait.Passport("AB1"), SyntheticPortrait.Passport("AB2"));
        Assert.NotEqual(SyntheticPortrait.Selfie("AB1", "one", false), SyntheticPortrait.Selfie("AB1", "one", true));
    }
}
