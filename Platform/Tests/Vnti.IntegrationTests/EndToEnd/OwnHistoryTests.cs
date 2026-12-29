using System.Net.Http.Json;
using System.Text.Json;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// ADR-063 (walkthrough item 5): a destination matches a new application against its OWN earlier decisions on the
/// person (document or identity lookup); the officer sees them and conditions read them as history.* facts. Synthetic data only.
/// </summary>
public sealed class OwnHistoryTests(PostgresFixture postgres)
{
    [Fact]
    public async Task A_second_application_shows_the_earlier_refusal_to_the_officer()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var home = stack.Client("home");
        var sim = stack.Client("simulators");
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");
        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, sim, $"own-{Guid.NewGuid():N}@example.test", ct));
        // A surname the screening simulator flags, so JM's officer decides.
        await TravellerFlow.ActivateProfileAsync(home, "Rana", "Watchlisted", "OWN0000001", ct);

        var officer = await TravellerFlow.SignedInAsync(stack, "JM", "officer@jm.vnti.test");
        await TravellerFlow.ApplyAndPayAsync(home, sim, ["JM"], ct);
        var first = await DecideNextAsync(officer, "Refuse", "documents-insufficient", ct);
        Assert.Empty(first.TryGetProperty("previousDecisions", out var none) && none.ValueKind == JsonValueKind.Array ? none.EnumerateArray().ToList() : []);
        await TravellerFlow.WaitForStatusAsync(home, "JM", "Refused", ct);

        // A new application after the refusal: JM's officer sees its own earlier refusal, found by passport and identity.
        // ADR-086: a new application after a refusal has an identity check of its own.
        await TravellerFlow.CheckIdentityAsync(home, ct);
        await TravellerFlow.ApplyAndPayAsync(home, sim, ["JM"], ct);
        var second = await DecideNextAsync(officer, null, null, ct);
        var previous = Assert.Single(second.GetProperty("previousDecisions").EnumerateArray());
        Assert.Equal("Refuse", previous.GetProperty("outcome").GetString());
        Assert.Equal("both", previous.GetProperty("matchedOn").GetString());
        Assert.Equal(first.GetProperty("summary").GetProperty("applicationNumber").GetString(), previous.GetProperty("applicationNumber").GetString());
    }

    /// <summary>Waits for the next case under review, returns its detail and, when an outcome is given, decides it.</summary>
    private static async Task<JsonElement> DecideNextAsync(HttpClient officer, string? outcome, string? reason, CancellationToken ct)
    {
        var queue = await PilotStack.WaitForAsync(() => officer.GetFromJsonAsync<JsonElement>("/api/countries/JM/applications?status=UnderReview", ct), q => q.GetArrayLength() == 1, "JM queue");
        var id = queue[0].GetProperty("id").GetGuid();
        var detail = await officer.GetFromJsonAsync<JsonElement>($"/api/countries/JM/applications/{id}", ct);
        if (outcome is not null)
        {
            (await officer.PostAsync($"/api/countries/JM/applications/{id}/claim", null, ct)).EnsureSuccessStatusCode();
            (await officer.PostAsJsonAsync($"/api/countries/JM/applications/{id}/decision", new { outcome, reasonCode = reason, reasonText = "Synthetic decision." }, ct)).EnsureSuccessStatusCode();
        }

        return detail;
    }
}
