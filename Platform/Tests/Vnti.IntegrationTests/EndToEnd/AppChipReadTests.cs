using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Vnti.Mrtd;
using Vnti.Mrtd.Simulation;
using Vnti.Simulation.Api;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// ADR-027: the traveller app reads the passport chip itself and sends EF.SOD and DG1 with the identity
/// verification. The Home runs the same Passive Authentication as for provider-relayed chips, against a CSCA
/// approved under dual control, and refuses any other data group (the face image is accepted only with a real capture, ADR-075).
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

    [Fact]
    public async Task The_home_service_checks_the_chip_is_not_a_copy_through_the_phone()
    {
        // ADR-063 (walkthrough item 7): Active and Chip Authentication with the home service as terminal; the phone relays.
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var issuer = new SyntheticChipIssuer();
        await ApproveIssuerAsync(stack, issuer, ct);
        using var genuine = new SimulatedChipKeys();
        using var other = new SimulatedChipKeys();

        var (home, number) = await TravellerWithPassportAsync(stack, "NOCHIPAA1", ct);
        var profile = await ReadAndVerifyAsync(home, issuer, number, genuine, genuine, ct);
        Assert.Equal("Verified", profile.GetProperty("documents")[0].GetProperty("chipStatus").GetString());
        Assert.Contains(profile.GetProperty("evidence").EnumerateArray(), e => e.GetProperty("kind").GetString() == "ChipAuthenticity" && e.GetProperty("outcome").GetString() == "Passed");

        // The same signed files on a chip with other private keys: Passive Authentication passes, the clone check fails.
        var (cloneHome, cloneNumber) = await TravellerWithPassportAsync(stack, "NOCHIPAA2", ct);
        var cloned = await ReadAndVerifyAsync(cloneHome, issuer, cloneNumber, genuine, other, ct);
        Assert.Equal("Failed", cloned.GetProperty("documents")[0].GetProperty("chipStatus").GetString());
        Assert.Contains(cloned.GetProperty("evidence").EnumerateArray(), e => e.GetProperty("kind").GetString() == "ChipAuthenticity" && e.GetProperty("outcome").GetString() == "Failed");

        // DG14/DG15 without a challenge: recorded as not checked, the chip stays verified by Passive Authentication.
        var (plainHome, plainNumber) = await TravellerWithPassportAsync(stack, "NOCHIPAA3", ct);
        var chip = issuer.Issue("KEN", plainNumber, "HOLDER", "APP", new DateOnly(1991, 3, 3), "face", new Dictionary<int, byte[]> { [14] = genuine.Dg14(), [15] = genuine.Dg15() });
        var plain = await (await plainHome.PostAsJsonAsync("/api/traveller/profile/verify-identity", new { faceToken = "face-aa-3", chip = new { sod = chip.Sod, dataGroups = new Dictionary<int, string> { [1] = chip.DataGroups[1], [14] = chip.DataGroups[14], [15] = chip.DataGroups[15] } } }, ct)).Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.Equal("Verified", plain.GetProperty("documents")[0].GetProperty("chipStatus").GetString());
        Assert.Contains(plain.GetProperty("evidence").EnumerateArray(), e => e.GetProperty("kind").GetString() == "ChipAuthenticity" && e.GetProperty("outcome").GetString() == "NotChecked");
    }

    [Fact]
    public async Task A_printed_mrz_read_on_the_phone_is_rechecked_and_recorded_as_low_assurance()
    {
        // ADR-063 (walkthrough item 9): no chip; the app's on-device OCR sends the printed MRZ.
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var (home, number) = await TravellerWithPassportAsync(stack, "NOCHIPMR1", ct);
        var profile = await home.GetFromJsonAsync<JsonElement>("/api/traveller/profile", ct);
        var surname = profile.GetProperty("personal").GetProperty("surname").GetString()!;

        var good = Td3("KEN", number, surname, "APP", "JOR", "910303", "340101");
        var broken = good[..^1] + (good[^1] == '0' ? '1' : '0');
        var refused = await home.PostAsJsonAsync("/api/traveller/profile/verify-identity", new { faceToken = "face-mrz-0", mrz = broken }, ct);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);

        var verified = await home.PostAsJsonAsync("/api/traveller/profile/verify-identity", new { faceToken = $"face-{Guid.NewGuid():N}", mrz = good }, ct);
        Assert.True(verified.IsSuccessStatusCode, await verified.Content.ReadAsStringAsync(ct));
        var evidence = (await verified.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("evidence").EnumerateArray().First(e => e.GetProperty("kind").GetString() == "DocumentDataMatch");
        Assert.Equal("Passed", evidence.GetProperty("outcome").GetString());

        // Another expiry than the passport on record is a mismatch.
        var (other, otherNumber) = await TravellerWithPassportAsync(stack, "NOCHIPMR2", ct);
        var otherSurname = (await other.GetFromJsonAsync<JsonElement>("/api/traveller/profile", ct)).GetProperty("personal").GetProperty("surname").GetString()!;
        var wrong = await (await other.PostAsJsonAsync("/api/traveller/profile/verify-identity", new { faceToken = $"face-{Guid.NewGuid():N}", mrz = Td3("KEN", otherNumber, otherSurname, "APP", "JOR", "910303", "330101") }, ct)).Content.ReadFromJsonAsync<JsonElement>(ct);
        var mismatch = wrong.GetProperty("evidence").EnumerateArray().First(e => e.GetProperty("kind").GetString() == "DocumentDataMatch");
        Assert.Equal("Failed", mismatch.GetProperty("outcome").GetString());
        Assert.Contains(mismatch.GetProperty("mismatches").EnumerateArray(), m => m.GetString() == "dateOfExpiry");
    }

    private static string Td3(string issuer, string number, string surname, string given, string nationality, string birth, string expiry)
    {
        var line1 = $"P<{issuer}{surname.ToUpperInvariant()}<<{given}".PadRight(44, '<');
        var field = number.PadRight(9, '<');
        var optional = new string('<', 14);
        var line2 = $"{field}{Mrz.CheckDigit(field)}{nationality}{birth}{Mrz.CheckDigit(birth)}<{expiry}{Mrz.CheckDigit(expiry)}{optional}{Mrz.CheckDigit(optional)}";
        line2 += Mrz.CheckDigit(line2[..10] + line2[13..20] + line2[21..43]);
        return line1 + "\n" + line2;
    }

    private static async Task<JsonElement> ReadAndVerifyAsync(HttpClient home, SyntheticChipIssuer issuer, string number, SimulatedChipKeys signed, SimulatedChipKeys inChip, CancellationToken ct)
    {
        var chip = issuer.Issue("KEN", number, "HOLDER", "APP", new DateOnly(1991, 3, 3), "face", new Dictionary<int, byte[]> { [14] = signed.Dg14(), [15] = signed.Dg15() });
        var key = new MrzKey(number, new DateOnly(1991, 3, 3), new DateOnly(2034, 1, 1));
        var lds = new Dictionary<ushort, byte[]>
        {
            [LdsFiles.Com] = Lds.EncodeCom(0x61, 0x75, 0x6E, 0x6F),
            [LdsFiles.Dg1] = Convert.FromBase64String(chip.DataGroups[1]),
            [LdsFiles.Dg2] = Convert.FromBase64String(chip.DataGroups[2]),
            [LdsFiles.ForDataGroup(14)] = Convert.FromBase64String(chip.DataGroups[14]),
            [LdsFiles.ForDataGroup(15)] = Convert.FromBase64String(chip.DataGroups[15]),
            [LdsFiles.Sod] = Convert.FromBase64String(chip.Sod),
        };

        // The phone: read, ask the home service for its challenge, relay it, send everything with the verification.
        var reader = new PassportReader(new SimulatedPassportChip(key, lds, chipKeys: inChip));
        var read = await reader.ReadAsync(key, new ChipReadOptions(ReadFace: false), cancellationToken: ct);
        var challenge = await (await home.PostAsJsonAsync("/api/traveller/profile/chip/challenge", new { dg14 = Convert.ToBase64String(read.Dg14!), dg15 = Convert.ToBase64String(read.Dg15!) }, ct)).Content.ReadFromJsonAsync<JsonElement>(ct);
        var ca = challenge.GetProperty("chipAuthentication");
        var answer = await reader.AuthenticateAsync(
            Convert.FromBase64String(challenge.GetProperty("activeAuthenticationChallenge").GetString()!),
            new ChipAuthenticationChallenge(ca.GetProperty("protocol").GetString()!, null, Convert.FromBase64String(ca.GetProperty("ephemeralPublicKey").GetString()!), Convert.FromBase64String(ca.GetProperty("command").GetString()!)),
            ct);
        var verified = await home.PostAsJsonAsync("/api/traveller/profile/verify-identity", new
        {
            faceToken = $"face-{Guid.NewGuid():N}",
            chip = new
            {
                sod = chip.Sod,
                dataGroups = new Dictionary<int, string> { [1] = Convert.ToBase64String(read.Dg1), [14] = Convert.ToBase64String(read.Dg14!), [15] = Convert.ToBase64String(read.Dg15!) },
                authenticityToken = challenge.GetProperty("token").GetString(),
                activeAuthenticationSignature = answer.ActiveAuthenticationSignature is { } s ? Convert.ToBase64String(s) : null,
                chipAuthenticationResponse = answer.ChipAuthenticationResponse is { } r ? Convert.ToBase64String(r) : null,
            },
        }, ct);
        Assert.True(verified.IsSuccessStatusCode, await verified.Content.ReadAsStringAsync(ct));
        return await verified.Content.ReadFromJsonAsync<JsonElement>(ct);
    }

    internal static async Task ApproveIssuerAsync(PilotStack stack, SyntheticChipIssuer issuer, CancellationToken ct)
    {
        var material = issuer.TrustMaterialFor("KEN");
        var admin = stack.Client("home");
        PilotStack.UseToken(admin, await PilotStack.SignInAsync(admin, "/auth/v1/platform/login", "admin@platform.vnti.test", PilotStack.Password));
        var admin2 = stack.Client("home");
        PilotStack.UseToken(admin2, await PilotStack.SignInAsync(admin2, "/auth/v1/platform/login", "admin2@platform.vnti.test", PilotStack.Password));
        var anchor = await (await admin.PostAsJsonAsync("/api/platform/trust-anchors", new { issuingCountry = "KEN", certificate = material.Certificate, source = "test: supplied by a participating government" }, ct)).Content.ReadFromJsonAsync<JsonElement>(ct);
        var anchorId = anchor.GetProperty("id").GetGuid();
        (await admin2.PostAsync($"/api/platform/trust-anchors/{anchorId}/approve", null, ct)).EnsureSuccessStatusCode();
        (await admin.PostAsJsonAsync($"/api/platform/trust-anchors/{anchorId}/crl", new { crl = material.Crl }, ct)).EnsureSuccessStatusCode();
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
