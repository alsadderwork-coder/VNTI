using System.Net.Http.Json;
using System.Text.Json;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// Fingerprint and iris (FR-BIO-002): sent only to a provider that declares the modality; a modality the routed
/// provider does not offer is recorded as not checked, never as passed.
/// </summary>
public sealed class BiometricModalityTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Fingerprint_and_iris_are_verified_where_the_provider_offers_them()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var sim = stack.Client("simulators");

        // JOR is routed to the global provider, which offers fingerprint and iris.
        var global = stack.Client("home");
        PilotStack.UseToken(global, await TravellerFlow.RegisterAndSignInAsync(global, sim, $"bio-{Guid.NewGuid():N}@example.test", ct));
        var evidence = await VerifyAsync(global, "JOR", ct);
        Assert.Equal(("Passed", "fingerprint"), Find(evidence, "FingerprintMatch"));
        Assert.Equal(("Passed", "iris"), Find(evidence, "IrisMatch"));

        // An TT national registers with the TT home service, whose provider (the pilot Gulf registration) offers face only.
        var gulf = stack.Client("home-tt");
        PilotStack.UseToken(gulf, await TravellerFlow.RegisterAndSignInAsync(gulf, sim, $"bio-{Guid.NewGuid():N}@example.test", ct));
        evidence = await VerifyAsync(gulf, "TTO", ct);
        Assert.Equal(("NotChecked", "fingerprint"), Find(evidence, "FingerprintMatch"));
        Assert.Equal(("NotChecked", "iris"), Find(evidence, "IrisMatch"));
        Assert.Equal("Passed", Find(evidence, "FaceMatch").Outcome);
    }

    private static async Task<JsonElement> VerifyAsync(HttpClient home, string nationality, CancellationToken ct)
    {
        (await home.PutAsJsonAsync("/api/traveller/profile/personal", new { declaresLatestVisit = true, givenNames = "Noor", surname = $"Bio{Guid.NewGuid():N}"[..10], dateOfBirth = "1993-02-02", nationality }, ct)).EnsureSuccessStatusCode();
        (await home.PostAsJsonAsync("/api/traveller/profile/documents", new { documentType = "P", issuingCountry = nationality, number = $"BI{Random.Shared.Next(1000000, 9999999)}", expiresOn = "2034-01-01" }, ct)).EnsureSuccessStatusCode();
        var response = await home.PostAsJsonAsync("/api/traveller/profile/verify-identity", new { faceToken = $"face-{Guid.NewGuid():N}", fingerprintToken = "fp-1", irisToken = "iris-1" }, ct);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(ct));
        return (await response.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("evidence");
    }

    private static (string Outcome, string? Modality) Find(JsonElement evidence, string kind)
    {
        var item = evidence.EnumerateArray().Single(e => e.GetProperty("kind").GetString() == kind);
        return (item.GetProperty("outcome").GetString()!, item.TryGetProperty("modality", out var m) && m.ValueKind == JsonValueKind.String ? m.GetString() : null);
    }
}
