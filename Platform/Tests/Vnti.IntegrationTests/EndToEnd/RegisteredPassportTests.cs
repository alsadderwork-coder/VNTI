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

    [Fact]
    public void A_simulated_portrait_is_the_same_person_each_time()
    {
        Assert.Equal(SyntheticPortrait.Passport("AB1"), SyntheticPortrait.Passport("AB1"));
        Assert.NotEqual(SyntheticPortrait.Passport("AB1"), SyntheticPortrait.Passport("AB2"));
        Assert.NotEqual(SyntheticPortrait.Selfie("AB1", "one", false), SyntheticPortrait.Selfie("AB1", "one", true));
    }
}
