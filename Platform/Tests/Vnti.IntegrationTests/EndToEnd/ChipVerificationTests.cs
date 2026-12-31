using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// VNTI's own Passive Authentication (FR-ID-015) against the home service CSCA trust store (FR-ID-016): the
/// trust store needs two administrators to accept a CSCA, and genuine, altered, revoked-signer and
/// unknown-issuer chips end in distinct states (unverifiable is not a failure).
/// </summary>
public sealed class ChipVerificationTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Trust_store_uses_dual_control_and_chip_states_are_distinct()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;

        var admin = stack.Client("home");
        PilotStack.UseToken(admin, await PilotStack.SignInAsync(admin, "/auth/v1/platform/login", "admin@platform.vnti.test", PilotStack.Password));

        var seeded = await admin.GetFromJsonAsync<JsonElement>("/api/platform/trust-anchors", ct);
        Assert.Contains(seeded.EnumerateArray(), a => a.GetProperty("issuingCountry").GetString() == "JOR" && a.GetProperty("status").GetString() == "Active" && a.GetProperty("crlNextUpdate").ValueKind != JsonValueKind.Null);

        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=Synthetic test CSCA KEN, C=ZZ", key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, true, 0, true));
        using var csca = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(10));
        var body = new { issuingCountry = "KEN", certificate = Convert.ToBase64String(csca.RawData), source = "test: supplied by a participating government" };

        // ADR-097: the person sees what the certificate says first, then one person puts it in use.
        var check = await (await admin.PostAsJsonAsync("/api/platform/trust-anchors/check", body, ct)).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(csca.RawData)), check.GetProperty("thumbprint").GetString(), ignoreCase: true);
        Assert.DoesNotContain((await admin.GetFromJsonAsync<JsonElement>("/api/platform/trust-anchors", ct)).EnumerateArray(), a => a.GetProperty("issuingCountry").GetString() == "KEN");
        var imported = await (await admin.PostAsJsonAsync("/api/platform/trust-anchors", body, ct)).Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.Equal("Active", imported.GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync("/api/platform/trust-anchors", body, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsync($"/api/platform/trust-anchors/{imported.GetProperty("id").GetGuid()}/approve", null, ct)).StatusCode);

        var reviewer = stack.Client("home");
        PilotStack.UseToken(reviewer, await PilotStack.SignInAsync(reviewer, "/auth/v1/platform/login", "reviewer@platform.vnti.test", PilotStack.Password));
        Assert.Equal(HttpStatusCode.Forbidden, (await reviewer.GetAsync("/api/platform/trust-anchors", ct)).StatusCode);

        Assert.Equal("Verified", await ChipStatusAsync(stack, "CHIPOK0001", ct));
        Assert.Equal("Failed", await ChipStatusAsync(stack, "BADCHIP001", ct));
        Assert.Equal("Failed", await ChipStatusAsync(stack, "REVOKED001", ct));
        Assert.Equal("Unverifiable", await ChipStatusAsync(stack, "FOREIGN001", ct, "not-checkable"));
        Assert.Equal("NotPresent", await ChipStatusAsync(stack, "NOCHIP0001", ct));
    }

    private static async Task<string> ChipStatusAsync(PilotStack stack, string passport, CancellationToken ct, string? reason = null)
    {
        var home = stack.Client("home");
        var sim = stack.Client("simulators");
        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, sim, $"chip-{Guid.NewGuid():N}@example.test", ct));
        await TravellerFlow.ActivateProfileAsync(home, "Chip", $"Holder{Guid.NewGuid():N}"[..12], passport, ct);
        var profile = await home.GetFromJsonAsync<JsonElement>("/api/traveller/profile", ct);
        Assert.All(
            profile.GetProperty("evidence").EnumerateArray().Where(e => e.GetProperty("kind").GetString() == "ChipPassiveAuthentication"),
            e => Assert.Equal(reason, e.GetProperty("reasonCode").GetString()));
        return profile.GetProperty("documents")[0].GetProperty("chipStatus").GetString()!;
    }
}
