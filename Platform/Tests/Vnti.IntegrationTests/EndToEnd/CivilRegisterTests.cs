using System.Formats.Asn1;
using System.Net;
using System.Net.Http.Json;
using System.Numerics;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Vnti.Simulation.Api;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// ADR-050: Jordan's simulated civil register and PKD page. A JOR passport passes document authenticity only when it
/// matches a person on the register; CSCA certificates and CRLs uploaded to the PKD page (certificate, CRL or CSCA
/// Master List) reach the home service's trust store through the periodic refresh, and other countries' certificates
/// in a master list are skipped. The register lives in its own PostgreSQL database.
/// </summary>
public sealed class CivilRegisterTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Register_decides_document_authenticity_and_uploaded_pkd_reaches_the_trust_store()
    {
        var ct = TestContext.Current.CancellationToken;
        var registerDb = new Npgsql.NpgsqlConnectionStringBuilder(await postgres.CreateEmptyDatabaseAsync($"e2e_sim_{Guid.NewGuid():N}"[..20])).ConnectionString;
        await using var stack = await PilotStack.StartAsync(
            postgres,
            configureHome: (_, builder) => builder.UseSetting("Seed:TrustMaterialRefreshSeconds", "1"),
            configureSimulators: builder =>
            {
                builder.UseSetting("Simulator:CivilRegister:Enabled", "true");
                builder.UseSetting("Simulator:CivilRegister:Enforce", "true");
                builder.UseSetting("Simulator:CivilRegister:Country", "JOR");
                builder.UseSetting("Simulator:CivilRegister:ConnectionString", registerDb);
            });
        var sim = stack.Client("simulators");

        // The page renders, and a post from another site is refused.
        Assert.Contains("civil register", await sim.GetStringAsync("/registry/jor", ct), StringComparison.OrdinalIgnoreCase);
        using (var foreign = new HttpRequestMessage(HttpMethod.Post, "/registry/jor/people") { Content = new FormUrlEncodedContent([]) })
        {
            foreign.Headers.Add("Origin", "https://elsewhere.example");
            Assert.Equal(HttpStatusCode.Forbidden, (await sim.SendAsync(foreign, ct)).StatusCode);
        }

        // A person with a photo (synthetic test data).
        var passport = $"T{Random.Shared.Next(1000000, 9999999)}";
        var surname = $"Reg{Guid.NewGuid():N}"[..10];
        using (var form = new MultipartFormDataContent
        {
            { new StringContent("Noor Ali"), "givenNames" },
            { new StringContent(surname), "surname" },
            { new StringContent("1991-03-03"), "dateOfBirth" },
            { new StringContent("F"), "sex" },
            { new StringContent("9911000000"), "nationalNumber" },
            { new StringContent(passport), "passportNumber" },
            { new StringContent("2034-01-01"), "passportExpiry" },
            { new ByteArrayContent([0xFF, 0xD8, 0xFF, 0xE0, 0, 0x10]), "photo", "face.jpg" },
        })
        {
            // The simulators' client follows the redirect back to the page, which shows the outcome.
            Assert.Contains("Person added.", await (await sim.PostAsync("/registry/jor/people", form, ct)).Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
        }

        var people = await sim.GetFromJsonAsync<JsonElement>("/registry/jor/people", ct);
        var person = people.EnumerateArray().Single(p => p.GetProperty("passportNumber").GetString() == passport);
        Assert.True(person.GetProperty("hasPhoto").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, (await sim.GetAsync($"/registry/jor/people/{person.GetProperty("id").GetGuid()}/photo", ct)).StatusCode);

        // A refused form says so in the error box and adds nobody.
        using (var form = new MultipartFormDataContent
        {
            { new StringContent("Noor Ali"), "givenNames" },
            { new StringContent(surname), "surname" },
            { new StringContent("1991-03-03"), "dateOfBirth" },
            { new StringContent("F"), "sex" },
            { new StringContent("9911000000"), "nationalNumber" },
            { new StringContent($"V{Random.Shared.Next(1000000, 9999999)}"), "passportNumber" },
            { new StringContent("2034-01-01"), "passportExpiry" },
            { new ByteArrayContent([0x47, 0x49, 0x46, 0x38]), "photo", "face.gif" },
        })
        {
            var page = await (await sim.PostAsync("/registry/jor/people", form, ct)).Content.ReadAsStringAsync(ct);
            Assert.Contains("class=\"result bad\" role=\"alert\">Not added. The photo must be a JPEG or PNG image.", page, StringComparison.Ordinal);
            Assert.Contains("People (1)", page, StringComparison.Ordinal);
        }

        // Matching names and date of birth pass against the register; a passport not on it fails (no
        // simulator trigger is in these numbers, so only the register decides).
        Assert.Equal("Passed", Find(await VerifyAsync(stack, "Noor Ali", surname, passport, ct), "DocumentAuthenticity"));
        Assert.Equal("Failed", Find(await VerifyAsync(stack, "Noor Ali", surname, $"U{Random.Shared.Next(1000000, 9999999)}", ct), "DocumentAuthenticity"));

        // One passport belongs to one profile, so each of the next travellers has their own on the register.
        async Task<string> RegisterAsync()
        {
            var number = $"T{Random.Shared.Next(1000000, 9999999)}";
            using var form = new MultipartFormDataContent
            {
                { new StringContent("Noor Ali"), "givenNames" }, { new StringContent(surname), "surname" }, { new StringContent("1991-03-03"), "dateOfBirth" },
                { new StringContent("F"), "sex" }, { new StringContent("9911000000"), "nationalNumber" }, { new StringContent(number), "passportNumber" }, { new StringContent("2034-01-01"), "passportExpiry" },
            };
            Assert.Contains("Person added.", await (await sim.PostAsync("/registry/jor/people", form, ct)).Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
            return number;
        }

        var (second, third) = (await RegisterAsync(), await RegisterAsync());

        // Ahmad 24 December 2026: what does not change the person does not fail the check: a space in the number, a hyphen,
        // names split differently between the fields.
        Assert.Equal("Passed", Find(await VerifyAsync(stack, "Noor", $"Ali-{surname}", $"{second[..1]} {second[1..]}", ct), "DocumentAuthenticity"));

        // A refusal says which kind of problem it is, never which detail; the register page shows the field to its operator.
        Assert.Equal("not-on-register", Reason(await VerifyAsync(stack, "Noor Ali", surname, $"W{Random.Shared.Next(1000000, 9999999)}", ct)));
        Assert.Equal("details-differ", Reason(await VerifyAsync(stack, "Noor", surname, third, ct)));
        var checks = WebUtility.HtmlDecode(await sim.GetStringAsync("/registry/jor", ct));
        Assert.Contains("given names: the register has \"NOOR ALI\", the profile has \"NOOR\"", checks, StringComparison.Ordinal);
        Assert.Contains("This passport number is not on the register.", checks, StringComparison.Ordinal);

        // PKD: a Master List with a JO CSCA and a foreign one; then the JO CSCA's CRL.
        using var joKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var jo = Csca("CN=Synthetic test CSCA, O=Test, C=JO", joKey);
        using var otherKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var other = Csca("CN=Synthetic test CSCA, C=ZZ", otherKey);
        var upload = await UploadAsync(sim, MasterList(jo, other), "list.ml", ct);
        Assert.Contains("1 new CSCA", upload, StringComparison.Ordinal);
        Assert.Contains("1 certificate(s) of other countries skipped", upload, StringComparison.Ordinal);
        var crl = new CertificateRevocationListBuilder().Build(jo, BigInteger.One, DateTimeOffset.UtcNow.AddDays(30), HashAlgorithmName.SHA256);
        Assert.Contains("1 CRL(s) taken", await UploadAsync(sim, crl, "jo.crl", ct), StringComparison.Ordinal);

        var material = await sim.GetFromJsonAsync<JsonElement>("/chip/v1/trust-material", ct);
        Assert.Contains(material.EnumerateArray(), m => m.GetProperty("certificate").GetString() == Convert.ToBase64String(jo.RawData) && m.GetProperty("crl").ValueKind == JsonValueKind.String);

        // The home service imports it within the refresh interval, with its CRL.
        var admin = stack.Client("home");
        PilotStack.UseToken(admin, await PilotStack.SignInAsync(admin, "/auth/v1/platform/login", "admin@platform.vnti.test", PilotStack.Password));
        var thumbprint = Convert.ToHexString(SHA256.HashData(jo.RawData));
        var anchors = await PilotStack.WaitForAsync(
            () => admin.GetFromJsonAsync<JsonElement>("/api/platform/trust-anchors", ct),
            a => a.EnumerateArray().Any(x => string.Equals(x.GetProperty("thumbprint").GetString(), thumbprint, StringComparison.OrdinalIgnoreCase) && x.GetProperty("crlNextUpdate").ValueKind != JsonValueKind.Null),
            "uploaded CSCA in the home trust store");
        var anchor = anchors.EnumerateArray().Single(x => string.Equals(x.GetProperty("thumbprint").GetString(), thumbprint, StringComparison.OrdinalIgnoreCase));
        Assert.Equal("JOR", anchor.GetProperty("issuingCountry").GetString());
        Assert.Equal("Active", anchor.GetProperty("status").GetString());
    }

    [Fact]
    public async Task People_of_the_local_seed_file_come_back_after_a_reset()
    {
        var ct = TestContext.Current.CancellationToken;
        var folder = Directory.CreateTempSubdirectory("vnti-register-").FullName;
        try
        {
            var path = Path.Combine(folder, "civil-register.json");
            CivilRegisterSeed Seed(ICivilRegisterStore store) => new(
                new CivilRegisterOptions { Enabled = true, SeedFile = path }, store, TimeProvider.System, Microsoft.Extensions.Logging.Abstractions.NullLogger<CivilRegisterSeed>.Instance);

            // What was added by hand, with the photo, is saved; the synthetic demo people are not.
            var before = new InMemoryCivilRegisterStore();
            byte[] photo = [0xFF, 0xD8, 0xFF, 0xE0, 0, 0x10];
            var person = new CivilPerson(Guid.NewGuid(), "9911000000", "NOOR ALI", "SAMPLE", new DateOnly(1991, 3, 3), "F", "T1234567", new DateOnly(2034, 1, 1), true, false, DateTimeOffset.UtcNow);
            await before.AddAsync(person, photo, "image/jpeg", ct);
            await before.AddAsync(CivilRegisterEndpoints.Synthetic("Demo", "Person", new DateOnly(1990, 1, 1), "D7654321", new DateOnly(2034, 1, 1), DateTimeOffset.UtcNow), null, null, ct);
            await File.WriteAllBytesAsync(path, await Seed(before).ExportAsync(ct), ct);

            var after = new InMemoryCivilRegisterStore();
            var seed = Seed(after);
            await seed.RunAsync(ct);
            var restored = Assert.Single(await after.PeopleAsync(ct));
            Assert.Equal(person with { Id = restored.Id, CreatedAt = restored.CreatedAt }, restored);
            Assert.Equal(photo, (await after.PhotoAsync(restored.Id, ct))!.Value.Photo);

            // The next start changes nothing.
            await seed.RunAsync(ct);
            Assert.Equal("Seed file: 0 added, 1 already on the register.", seed.Status);

            // A mistake in the file is named by its place, without the value.
            await File.WriteAllTextAsync(path, """{"people":[{"givenNames":"Noor","surname":"Secret","dateOfBirth":"3 March","sex":"F","nationalNumber":"1","passportNumber":"T7654321","passportExpiry":"2034-01-01"}]}""", ct);
            await seed.RunAsync(ct);
            Assert.Contains("person 1: Dates are yyyy-mm-dd.", seed.Status, StringComparison.Ordinal);
            await File.WriteAllTextAsync(path, """{"people": [ Secret""", ct);
            await seed.RunAsync(ct);
            Assert.Equal("The seed file is not valid JSON (line 1).", seed.Status);

            // No file, no change.
            File.Delete(path);
            var empty = new InMemoryCivilRegisterStore();
            await Seed(empty).RunAsync(ct);
            Assert.Empty(await empty.PeopleAsync(ct));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Theory]
    [InlineData(true, "failed")] // Tries, and stops because this test configures no home service.
    [InlineData(false, "not run")]
    public async Task Demo_travellers_are_created_at_start_only_when_switched_on(bool atStartup, string status)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var services = new ServiceCollection().AddHttpClient().BuildServiceProvider();
        using var seeder = new DemoSeeder(
            new DemoSeedOptions { Enabled = true, AtStartup = atStartup, TravellerPassword = "synthetic", Countries = "JM" },
            new SimulatorOptions(),
            new SimulatorState(),
            services.GetRequiredService<IHttpClientFactory>(),
            new CivilRegisterOptions(),
            new InMemoryCivilRegisterStore(),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<DemoSeeder>.Instance);

        await seeder.StartAsync(ct);
        await seeder.ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(30), ct);

        Assert.StartsWith(status, seeder.LastRunStatus, StringComparison.Ordinal);
    }

    [Fact]
    public void Demo_travellers_belong_to_the_same_home_in_the_simulators_and_the_sign_in_lists()
    {
        Assert.Equal(Vnti.Admin.DevSetup.DemoData.TravellerNationalities, DemoSeeder.Nationalities);
        Assert.Equal(
            Vnti.Admin.DevSetup.DemoCountries.All.ToDictionary(c => c.Nationality, c => c.Code).OrderBy(p => p.Key),
            DemoSeeder.MemberOf.OrderBy(p => p.Key));
        foreach (var countries in new[] { new[] { "JM", "TT", "BB", "JO" }, ["JM", "TT", "BB"], ["JM", "TT", "BB", "GY", "BS", "HT", "SR", "BZ", "JO"], [.. Vnti.Admin.DevSetup.DemoCountries.AllCodes] })
        {
            var options = new DemoSeedOptions { Countries = string.Join(',', countries) };
            for (var i = 1; i <= Vnti.Admin.DevSetup.DemoData.Travellers; i++)
            {
                Assert.Equal(Vnti.Admin.DevSetup.DemoData.HomeOf(i, countries), options.HomeOf(i));
            }
        }

        // Jordanian and Jamaican demo travellers sit at their own country's home when it runs.
        Assert.Equal("JO", Vnti.Admin.DevSetup.DemoData.HomeOf(6, ["JM", "TT", "BB", "JO"]));
        Assert.Equal("JM", Vnti.Admin.DevSetup.DemoData.HomeOf(1, ["JM", "TT", "BB", "JO"]));
    }

    [Fact]
    public void Demo_travellers_apply_where_the_platform_accepts_them()
    {
        foreach (var countries in new[] { new[] { "JM", "TT", "JO" }, ["JM", "TT"], ["JM", "TT", "BB", "GY", "BS", "HT", "SR", "BZ", "JO"], [.. Vnti.Admin.DevSetup.DemoCountries.AllCodes] })
        {
            var options = new DemoSeedOptions { Countries = string.Join(',', countries) };
            for (var i = 1; i <= Vnti.Admin.DevSetup.DemoData.Travellers; i++)
            {
                var destinations = options.DestinationsOf(i);
                var national = DemoSeeder.MemberOf.TryGetValue(DemoSeeder.Nationalities[i - 1], out var own) && countries.Contains(own);
                Assert.NotEmpty(destinations);
                Assert.Equal(destinations.Distinct(), destinations);
                Assert.All(destinations, d => Assert.Contains(d, countries));
                // A member's national never names their own country; everyone else includes the one that holds the profile.
                Assert.Equal(!national, destinations.Contains(options.HomeOf(i)));
            }
        }
    }

    [Fact]
    public async Task Every_demo_traveller_is_created_and_applies()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var stack = await PilotStack.StartAsync(
            postgres,
            (country, builder) =>
            {
                builder.UseSetting("Seed:CountryPack", "true");
                builder.UseSetting("Workflow:Connections:national-register:BaseUrl", $"http://simulators/national/v1/{country}/");
                builder.UseSetting("Workflow:AllowedHosts:0", "simulators");
            },
            configureSimulators: builder =>
            {
                builder.UseSetting("Simulator:Seed:Countries", "JM,TT");
                builder.UseSetting("Simulator:Seed:QuietSeconds", "3");
                builder.UseSetting("Simulator:Seed:TravellerPassword", PilotStack.Password);
            });

        // Seeding is off at start-up here, so the test runs it once itself.
        var seeder = stack.Simulators.Services.GetRequiredService<DemoSeeder>();
        Assert.Equal(12, await seeder.RunAsync(ct));
        Assert.Equal("done: 12 new demo traveller(s)", seeder.LastRunStatus);
    }

    private static async Task<JsonElement> VerifyAsync(PilotStack stack, string givenNames, string surname, string passport, CancellationToken ct)
    {
        var home = stack.Client("home");
        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, stack.Client("simulators"), $"reg-{Guid.NewGuid():N}@example.test", ct));
        (await home.PutAsJsonAsync("/api/traveller/profile/personal", new { declaresLatestVisit = true, givenNames, surname, dateOfBirth = "1991-03-03", nationality = "JOR" }, ct)).EnsureSuccessStatusCode();
        (await home.PostAsJsonAsync("/api/traveller/profile/documents", new { documentType = "P", issuingCountry = "JOR", number = passport, expiresOn = "2034-01-01" }, ct)).EnsureSuccessStatusCode();
        var response = await home.PostAsJsonAsync("/api/traveller/profile/verify-identity", new { faceToken = $"face-{Guid.NewGuid():N}" }, ct);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(ct));
        return (await response.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("evidence");
    }

    private static string? Reason(JsonElement evidence) =>
        evidence.EnumerateArray().Single(e => e.GetProperty("kind").GetString() == "DocumentAuthenticity").GetProperty("reasonCode").GetString();

    private static string Find(JsonElement evidence, string kind) =>
        evidence.EnumerateArray().Single(e => e.GetProperty("kind").GetString() == kind).GetProperty("outcome").GetString()!;

    private static async Task<string> UploadAsync(HttpClient sim, byte[] file, string name, CancellationToken ct)
    {
        using var form = new MultipartFormDataContent { { new ByteArrayContent(file), "file", name } };
        var response = await sim.PostAsync("/registry/jor/pkd", form, ct);
        return System.Net.WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync(ct));
    }

    private static X509Certificate2 Csca(string subject, ECDsa key)
    {
        var request = new CertificateRequest(subject, key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, true, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
        return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(10));
    }

    /// <summary>A CSCA Master List (Doc 9303 Part 12): CMS SignedData over CscaMasterList, signed by a throwaway signer.</summary>
    private static byte[] MasterList(params X509Certificate2[] certificates)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            writer.WriteInteger(0);
            using (writer.PushSetOf())
            {
                foreach (var certificate in certificates)
                {
                    writer.WriteEncodedValue(certificate.RawData);
                }
            }
        }

        using var signerKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var signer = new CertificateRequest("CN=Synthetic master list signer, C=JO", signerKey, HashAlgorithmName.SHA256).CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1));
        var cms = new SignedCms(new ContentInfo(new Oid("2.23.136.1.1.2"), writer.Encode()));
        cms.ComputeSignature(new CmsSigner(signer));
        return cms.Encode();
    }
}
