using System.Net.Http.Json;
using System.Text.Json;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>ADR-063 (walkthrough item 6): typed details that the chip does not show are refused. Synthetic data only.</summary>
public sealed class DocumentDataMatchTests(PostgresFixture postgres)
{
    [Fact]
    public async Task A_chip_with_another_date_of_birth_sends_the_profile_back_for_correction()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var home = stack.Client("home");
        var sim = stack.Client("simulators");
        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, sim, $"dg1-{Guid.NewGuid():N}@example.test", ct));
        // The simulator's chip for a MISMATCH number carries the next day as date of birth.
        await TravellerFlow.ActivateProfileAsync(home, "Lina", "Haddad", "MISMATCH01", ct);

        var profile = await home.GetFromJsonAsync<JsonElement>("/api/traveller/profile", ct);
        Assert.Equal("CorrectionRequired", profile.GetProperty("status").GetString());
        var match = profile.GetProperty("evidence").EnumerateArray().Single(e => e.GetProperty("kind").GetString() == "DocumentDataMatch");
        Assert.Equal("Failed", match.GetProperty("outcome").GetString());
        Assert.Equal(["dateOfBirth"], match.GetProperty("mismatches").EnumerateArray().Select(m => m.GetString()).ToArray());

        // A passport whose chip agrees is matched and the profile becomes active.
        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, sim, $"dg1-{Guid.NewGuid():N}@example.test", ct));
        await TravellerFlow.ActivateProfileAsync(home, "Maya", "Khoury", "DGMATCH01", ct);
        profile = await home.GetFromJsonAsync<JsonElement>("/api/traveller/profile", ct);
        Assert.Equal("Active", profile.GetProperty("status").GetString());
        Assert.Contains(profile.GetProperty("evidence").EnumerateArray(), e => e.GetProperty("kind").GetString() == "DocumentDataMatch" && e.GetProperty("outcome").GetString() == "Passed");
    }
}
