using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Vnti.Simulation.Api;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// ADR-027: the traveller app reads the passport chip itself and sends EF.SOD and DG1 with the identity
/// verification. The Home runs the same Passive Authentication as for provider-relayed chips, against a CSCA
/// approved under dual control, and refuses any other data group (the face image stays on the phone).
/// </summary>
public sealed class AppChipReadTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Chip_read_by_the_app_is_passively_authenticated_and_limited_to_sod_and_dg1()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;

        // A government outside the seeded set supplies its CSCA and CRL; two administrators approve it.
        var issuer = new SyntheticChipIssuer();
        var material = issuer.TrustMaterialFor("KEN");
        var admin = stack.Client("home");
        PilotStack.UseToken(admin, await PilotStack.SignInAsync(admin, "/auth/v1/platform/login", "admin@platform.vnti.test", PilotStack.Password));
        var admin2 = stack.Client("home");
        PilotStack.UseToken(admin2, await PilotStack.SignInAsync(admin2, "/auth/v1/platform/login", "admin2@platform.vnti.test", PilotStack.Password));
        var anchor = await (await admin.PostAsJsonAsync("/api/platform/trust-anchors", new { issuingCountry = "KEN", certificate = material.Certificate, source = "test: supplied by a participating government" }, ct)).Content.ReadFromJsonAsync<JsonElement>(ct);
        var anchorId = anchor.GetProperty("id").GetGuid();
        (await admin2.PostAsync($"/api/platform/trust-anchors/{anchorId}/approve", null, ct)).EnsureSuccessStatusCode();
        (await admin.PostAsJsonAsync($"/api/platform/trust-anchors/{anchorId}/crl", new { crl = material.Crl }, ct)).EnsureSuccessStatusCode();

        // The provider reports no chip for NOCHIP numbers, so only the app's read can verify it.
        var (home, number) = await TravellerWithPassportAsync(stack, "NOCHIPAPP1", ct);
        var chip = issuer.Issue("KEN", number, "HOLDER", "APP", new DateOnly(1991, 3, 3), "face");
        var withDg2 = await home.PostAsJsonAsync("/api/traveller/profile/verify-identity", new { faceToken = "face-app-1", chip = new { sod = chip.Sod, dataGroups = chip.DataGroups } }, ct);
        Assert.Equal(HttpStatusCode.BadRequest, withDg2.StatusCode);

        var verified = await home.PostAsJsonAsync("/api/traveller/profile/verify-identity", new { faceToken = "face-app-1", chip = new { sod = chip.Sod, dataGroups = new Dictionary<int, string> { [1] = chip.DataGroups[1] } } }, ct);
        verified.EnsureSuccessStatusCode();
        var profile = await verified.Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.Equal("Verified", profile.GetProperty("documents")[0].GetProperty("chipStatus").GetString());

        // A genuine chip of another passport does not verify this one.
        var (other, _) = await TravellerWithPassportAsync(stack, "NOCHIPAPP2", ct);
        var mismatch = await other.PostAsJsonAsync("/api/traveller/profile/verify-identity", new { faceToken = "face-app-2", chip = new { sod = chip.Sod, dataGroups = new Dictionary<int, string> { [1] = chip.DataGroups[1] } } }, ct);
        mismatch.EnsureSuccessStatusCode();
        Assert.Equal("Failed", (await mismatch.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("documents")[0].GetProperty("chipStatus").GetString());
    }

    private static async Task<(HttpClient Home, string Number)> TravellerWithPassportAsync(PilotStack stack, string number, CancellationToken ct)
    {
        var home = stack.Client("home");
        var sim = stack.Client("simulators");
        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, sim, $"appchip-{Guid.NewGuid():N}@example.test", ct));
        (await home.PutAsJsonAsync("/api/traveller/profile/personal", new { declaresLatestVisit = true, givenNames = "App", surname = $"Holder{Guid.NewGuid():N}"[..12], dateOfBirth = "1991-03-03", nationality = "JOR" }, ct)).EnsureSuccessStatusCode();
        (await home.PostAsJsonAsync("/api/traveller/profile/documents", new { documentType = "P", issuingCountry = "KEN", number, expiresOn = "2034-01-01" }, ct)).EnsureSuccessStatusCode();
        return (home, number);
    }
}
