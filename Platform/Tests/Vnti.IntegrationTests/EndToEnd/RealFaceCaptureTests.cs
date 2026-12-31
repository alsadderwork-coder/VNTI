using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Vnti.Simulation.Api;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// ADR-075: the traveller app's real identity check, end to end through the home service and the country's Business host,
/// against a stand-in for the Regula Face API (its documented requests and answers, synthetic faces). It shows what VNTI
/// decides around the provider: one capture per traveller and per use, a portrait only from a chip the issuing country
/// signed, no simulated capture, and nothing granted when the provider is away. It says nothing about face accuracy.
/// </summary>
public sealed class RealFaceCaptureTests(PostgresFixture postgres)
{
    private static readonly DateOnly Birth = new(1991, 3, 3);

    private static Task<PilotStack> StartAsync(PostgresFixture postgres, FaceApi api, bool acceptSimulated = false, bool compareUnverified = false) => PilotStack.StartAsync(postgres, faceApi: () => api.Handler(), configureHome: (_, builder) =>
    {
        builder.UseSetting("Home:IdentityCapture:ServiceUrl", "https://face.example.test/");
        builder.UseSetting("Home:IdentityCapture:AcceptSimulatedCaptures", acceptSimulated ? "true" : "");
        builder.UseSetting("Home:IdentityCapture:CompareUnverifiedChips", compareUnverified ? "true" : "false");
        builder.UseSetting("Home:IdentityCapture:Assurance:0:Check", "Liveness");
        builder.UseSetting("Home:IdentityCapture:Assurance:0:Level", "1");
        builder.UseSetting("Home:IdentityCapture:Assurance:0:Report", "test");
        builder.UseSetting("Home:IdentityCapture:Assurance:1:Check", "FaceMatch");
        builder.UseSetting("Home:IdentityCapture:Assurance:1:Level", "1");
        builder.UseSetting("Home:IdentityCapture:Assurance:1:Report", "test");
    });

    [Fact]
    public async Task A_live_face_that_matches_the_chip_photo_activates_the_profile_and_clears_a_trip()
    {
        var api = new FaceApi();
        await using var stack = await StartAsync(postgres, api);
        var ct = TestContext.Current.CancellationToken;
        var issuer = new SyntheticChipIssuer();
        await AppChipReadTests.ApproveIssuerAsync(stack, issuer, ct);
        var (home, number) = await TravellerAsync(stack, "NOCHIPRF1", ct);
        var chip = await ChipAsync(home, issuer, number, "alice", ct);

        var opened = await OpenAsync(home, ct);
        Assert.Equal("regula-face", opened.GetProperty("provider").GetString());
        Assert.Equal("https://face.example.test", opened.GetProperty("serviceUrl").GetString());
        var tag = opened.GetProperty("tag").GetString()!;
        Assert.Matches("^[A-Za-z0-9_-]{1,36}$", tag);

        var profile = await ReadAsync(await VerifyAsync(home, api.Capture(tag, "alice"), chip, ct), ct);
        Assert.True(profile.GetProperty("status").GetString() == "Active", profile.ToString());
        Assert.Equal(("Passed", "regula-face"), Evidence(profile, "Liveness"));
        Assert.Equal(("Passed", "regula-face"), Evidence(profile, "FaceMatch"));
        Assert.Equal(("Passed", "vnti-home"), Evidence(profile, "DocumentAuthenticity"));
        Assert.Equal(("Passed", "vnti-home"), Evidence(profile, "ChipPassiveAuthentication"));
        Assert.Equal(("NotChecked", "vnti-home"), Evidence(profile, "InjectionDetection"));
        Assert.Empty(api.Sessions); // the selfie is deleted at the provider once judged

        // The pre-clearance and a trip under it, with a new live face and the photo the phone kept.
        var sim = stack.Client("simulators");
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");
        await TravellerFlow.ApplyAndPayAsync(home, sim, ["JM"], ct);
        await TripTests.GrantAsync(stack, home, ct);
        var draftId = (await home.GetFromJsonAsync<JsonElement>("/api/traveller/applications", ct)).EnumerateArray().Single(a => a.GetProperty("destination").GetString() == "JM").GetProperty("id").GetGuid();
        var departure = DateTimeOffset.UtcNow.AddHours(3);
        async Task<HttpResponseMessage> TripAsync(string who, string? portrait) => await home.PostAsJsonAsync("/api/traveller/trips", new
        {
            draftId, mode = "air", arrivalDate = DateOnly.FromDateTime(departure.UtcDateTime), departureDate = DateOnly.FromDateTime(departure.UtcDateTime), purpose = "business", stayDays = 5, passportConfirmed = true,
            faceToken = api.Capture((await OpenAsync(home, ct)).GetProperty("tag").GetString()!, who), portraitDg2 = portrait,
        }, ct);

        await RefusedAsync(await TripAsync("alice", null), "chip", ct);
        await RefusedAsync(await TripAsync("mallory", Convert.ToBase64String(Dg2("mallory"))), "chip", ct); // a photo the passport does not hold
        await RefusedAsync(await TripAsync("mallory", chip.DataGroups[2]), "faceToken", ct);
        var trip = await TripAsync("alice", chip.DataGroups[2]);

        // The seeded service sells entry rights to some nationalities first (ADR-074); the identity re-check comes before that.
        var text = await trip.Content.ReadAsStringAsync(ct);
        Assert.True(trip.IsSuccessStatusCode, text);
        Assert.True(JsonDocument.Parse(text).RootElement.GetProperty("identityRechecked").GetBoolean());
    }

    [Fact]
    public async Task The_passport_is_read_once_in_its_own_step_and_the_selfie_follows_later()
    {
        // ADR-083: the chip read stands on its own; the identity check after it is a selfie and nothing else.
        var api = new FaceApi();
        await using var stack = await StartAsync(postgres, api);
        var ct = TestContext.Current.CancellationToken;
        var issuer = new SyntheticChipIssuer();
        await AppChipReadTests.ApproveIssuerAsync(stack, issuer, ct);
        var home = stack.Client("home");
        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, stack.Client("simulators"), $"step-{Guid.NewGuid():N}@example.test", ct));
        var surname = $"STEP{Guid.NewGuid().ToString("N").Aggregate("", (t, c) => t + (char)('A' + (c % 26)))}"[..12];
        var chip = issuer.Issue("KEN", "NOCHIPST1", surname, "ANNA MARIA", Birth, "alice", new Dictionary<int, byte[]> { [2] = Dg2("alice") }, new DateOnly(2034, 1, 1));
        Task<HttpResponseMessage> ReadChipAsync(SyntheticChip c) => home.PostAsJsonAsync("/api/traveller/profile/passport/chip", new { sod = c.Sod, dataGroups = c.DataGroups }, ct);

        // A chip whose data was changed is refused and leaves nothing behind.
        var forged = new SyntheticChip(chip.Sod, new Dictionary<int, string> { [1] = chip.DataGroups[1], [2] = Convert.ToBase64String(Dg2("mallory")) });
        await RefusedAsync(await ReadChipAsync(forged), "chip-refused", ct);
        Assert.Equal(0, (await home.GetFromJsonAsync<JsonElement>("/api/traveller/profile", ct)).GetProperty("documents").GetArrayLength());

        // The passport gives the name, date of birth, nationality, number, issuing country and expiry date.
        var read = await ReadAsync(await ReadChipAsync(chip), ct);
        var personal = read.GetProperty("personal");
        Assert.Equal(($"ANNA MARIA {surname}", "1991-03-03", "KEN"), (personal.GetProperty("fullName").GetString(), personal.GetProperty("dateOfBirth").GetString(), personal.GetProperty("nationality").GetString()));
        var document = Assert.Single(read.GetProperty("documents").EnumerateArray());
        Assert.Equal(("KEN", "2034-01-01", true, "Verified"), (document.GetProperty("issuingCountry").GetString(), document.GetProperty("expiresOn").GetString(), document.GetProperty("chipRead").GetBoolean(), document.GetProperty("chipStatus").GetString()));

        // The name typed as one field, in another case, stays divided as the passport divides it.
        (await home.PutAsJsonAsync("/api/traveller/profile/personal", new { fullName = $"Anna Maria {surname}", dateOfBirth = "1991-03-03", nationality = "KEN", declaresLatestVisit = true }, ct)).EnsureSuccessStatusCode();
        Assert.Equal(surname, (await home.GetFromJsonAsync<JsonElement>("/api/traveller/profile", ct)).GetProperty("personal").GetProperty("surname").GetString());

        // A failed selfie does not ask for the passport again; the next one passes with the same read.
        async Task<JsonElement> SelfieAsync(string who) => await ReadAsync(await home.PostAsJsonAsync("/api/traveller/profile/verify-identity", new { faceToken = api.Capture((await OpenAsync(home, ct)).GetProperty("tag").GetString()!, who) }, ct), ct);
        var stranger = await SelfieAsync("mallory");
        Assert.NotEqual("Active", stranger.GetProperty("status").GetString());
        Assert.True(stranger.GetProperty("documents")[0].GetProperty("chipRead").GetBoolean());
        var done = await SelfieAsync("alice");
        Assert.True(done.GetProperty("status").GetString() == "Active", done.ToString());
        Assert.Equal(("Passed", "vnti-home"), Evidence(done, "ChipPassiveAuthentication"));

        // ADR-086: the traveller may check again, with the passport read again. A selfie of someone else leaves the earlier check as it was.
        async Task<HttpResponseMessage> TryAsync(string who) => await home.PostAsJsonAsync("/api/traveller/profile/verify-identity", new { faceToken = api.Capture((await OpenAsync(home, ct)).GetProperty("tag").GetString()!, who) }, ct);
        await RefusedAsync(await TryAsync("alice"), "chip", ct);
        Assert.Equal("Active", (await ReadAsync(await ReadChipAsync(chip), ct)).GetProperty("status").GetString());
        var failed = await SelfieAsync("mallory");
        Assert.Equal(("Active", false), (failed.GetProperty("status").GetString(), failed.GetProperty("identityCheckDue").GetBoolean()));
        Assert.Equal("Active", (await SelfieAsync("alice")).GetProperty("status").GetString());

        // The next application (here: after a discarded one) needs both again; what was read for the first no longer counts.
        await using (var connection = new Npgsql.NpgsqlConnection(stack.VaultDatabase))
        {
            await connection.OpenAsync(ct);
            await using var command = new Npgsql.NpgsqlCommand("UPDATE traveller SET identity_used_at = now(), version = version + 1", connection);
            await command.ExecuteNonQueryAsync(ct);
        }

        var next = await home.GetFromJsonAsync<JsonElement>("/api/traveller/profile", ct);
        Assert.Equal((true, false), (next.GetProperty("identityCheckDue").GetBoolean(), next.GetProperty("documents")[0].GetProperty("chipRead").GetBoolean()));
        next = await ReadAsync(await ReadChipAsync(chip), ct);
        Assert.Equal((true, true), (next.GetProperty("identityCheckDue").GetBoolean(), next.GetProperty("documents")[0].GetProperty("chipRead").GetBoolean()));
        Assert.False((await SelfieAsync("alice")).GetProperty("identityCheckDue").GetBoolean());
    }

    [Fact]
    public async Task The_photo_of_a_picture_of_the_page_is_shown_to_the_traveller()
    {
        var api = new FaceApi();
        await using var stack = await StartAsync(postgres, api);
        var ct = TestContext.Current.CancellationToken;
        var (home, _) = await TravellerAsync(stack, "NOCHIPPG1", ct);
        var added = await home.PostAsJsonAsync("/api/traveller/profile/documents", new { documentType = "P", number = "NOCHIPPG2", expiresOn = "2034-01-01", withoutChip = true, chipUnreadable = true }, ct);
        var id = (await ReadAsync(added, ct)).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.NotFound, (await home.GetAsync($"/api/traveller/profile/documents/{id}/portrait", ct)).StatusCode);
        Task<HttpResponseMessage> PageAsync(string who) => home.PostAsJsonAsync($"/api/traveller/profile/documents/{id}/page", new { mediaType = "image/png", contentBase64 = Convert.ToBase64String(SyntheticPortrait.Passport(who)) }, ct);

        api.Face = null;
        await RefusedAsync(await PageAsync("nobody"), "no-face", ct);
        api.Face = [0xFF, 0xD8, 0xFF, 0x07];
        (await PageAsync("alice")).EnsureSuccessStatusCode();
        Assert.Equal(api.Face, await home.GetByteArrayAsync($"/api/traveller/profile/documents/{id}/portrait", ct));
        var (other, _) = await TravellerAsync(stack, "NOCHIPPG3", ct);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/traveller/profile/documents/{id}/portrait", ct)).StatusCode);
    }

    [Fact]
    public async Task Every_other_capture_is_refused_or_leaves_the_profile_unverified()
    {
        var api = new FaceApi();
        await using var stack = await StartAsync(postgres, api);
        var ct = TestContext.Current.CancellationToken;
        var issuer = new SyntheticChipIssuer();
        await AppChipReadTests.ApproveIssuerAsync(stack, issuer, ct);
        var (home, number) = await TravellerAsync(stack, "NOCHIPRF2", ct);
        var chip = await ChipAsync(home, issuer, number, "bob", ct);
        async Task<string> TagAsync(HttpClient who) => (await OpenAsync(who, ct)).GetProperty("tag").GetString()!;

        // A simulated capture, a tag of our own making and another traveller's tag.
        await RefusedAsync(await VerifyAsync(home, $"face-{Guid.NewGuid():N}", chip, ct), "face", ct);
        await RefusedAsync(await VerifyAsync(home, api.Capture("vnti1-made-up", "bob"), chip, ct), "face", ct);
        var (other, _) = await TravellerAsync(stack, "NOCHIPRF3", ct);
        await RefusedAsync(await VerifyAsync(home, api.Capture(await TagAsync(other), "bob"), chip, ct), "face", ct);

        // No chip, or a chip without its photo.
        await RefusedAsync(await home.PostAsJsonAsync("/api/traveller/profile/verify-identity", new { faceToken = api.Capture(await TagAsync(home), "bob") }, ct), "chip", ct);
        var noPhoto = new SyntheticChip(chip.Sod, new Dictionary<int, string> { [1] = chip.DataGroups[1] });
        await RefusedAsync(await VerifyAsync(home, api.Capture(await TagAsync(home), "bob"), noPhoto, ct), "chip", ct);

        // The provider's session belongs to another tag than the one sent: the server's record decides.
        var borrowed = api.Capture(await TagAsync(other), "bob").Split('.')[1];
        var swapped = await ReadAsync(await VerifyAsync(home, $"rgl1.{borrowed}.{await TagAsync(home)}", chip, ct), ct);
        Assert.Equal("Failed", Evidence(swapped, "Liveness").Outcome);
        Assert.Equal("NotChecked", Evidence(swapped, "FaceMatch").Outcome);
        Assert.NotEqual("Active", swapped.GetProperty("status").GetString());

        // A photo of a person, another person, and a photo swapped in the chip data: never verified, never compared with it.
        var spoof = await ReadAsync(await VerifyAsync(home, api.Capture(await TagAsync(home), "bob", live: false), chip, ct), ct);
        Assert.Equal("Failed", Evidence(spoof, "Liveness").Outcome);
        var stranger = await ReadAsync(await VerifyAsync(home, api.Capture(await TagAsync(home), "mallory"), chip, ct), ct);
        Assert.Equal("Failed", Evidence(stranger, "FaceMatch").Outcome);
        Assert.NotEqual("Active", stranger.GetProperty("status").GetString());
        var before = api.Matches;
        var forged = new SyntheticChip(chip.Sod, new Dictionary<int, string> { [1] = chip.DataGroups[1], [2] = Convert.ToBase64String(Dg2("mallory")) });
        var forgery = await ReadAsync(await VerifyAsync(home, api.Capture(await TagAsync(home), "mallory"), forged, ct), ct);
        Assert.Equal("Failed", forgery.GetProperty("documents")[0].GetProperty("chipStatus").GetString());
        Assert.Equal("Failed", Evidence(forgery, "DocumentAuthenticity").Outcome);
        Assert.Equal("NotChecked", Evidence(forgery, "FaceMatch").Outcome);
        Assert.Equal(before, api.Matches);

        // The provider is away: nothing is recorded, and the same capture still works afterwards. Then it is used up.
        var token = api.Capture(await TagAsync(home), "bob");
        api.Down = true;
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await VerifyAsync(home, token, chip, ct)).StatusCode);
        api.Down = false;
        Assert.Equal("Active", (await ReadAsync(await VerifyAsync(home, token, chip, ct), ct)).GetProperty("status").GetString());
        api.Restore(token, "bob");
        Assert.Equal(HttpStatusCode.Conflict, (await VerifyAsync(home, token, chip, ct)).StatusCode);
    }

    [Fact]
    public async Task A_chip_whose_country_certificate_is_missing_is_not_compared()
    {
        var api = new FaceApi();
        await using var stack = await StartAsync(postgres, api);
        var ct = TestContext.Current.CancellationToken;
        var issuer = new SyntheticChipIssuer(); // its CSCA is not approved here
        var (home, number) = await TravellerAsync(stack, "NOCHIPRF4", ct);
        var chip = await ChipAsync(home, issuer, number, "carol", ct);
        var token = api.Capture((await OpenAsync(home, ct)).GetProperty("tag").GetString()!, "carol");
        var profile = await ReadAsync(await VerifyAsync(home, token, chip, ct), ct);
        Assert.Equal("Unverifiable", profile.GetProperty("documents")[0].GetProperty("chipStatus").GetString());
        Assert.Equal("NotChecked", Evidence(profile, "FaceMatch").Outcome);
        Assert.NotEqual("Active", profile.GetProperty("status").GetString());
        Assert.Equal(0, api.Matches);
    }

    /// <summary>Ahmad, 25 December 2026: a test stack without the country's revocation list still compares the two pictures.</summary>
    [Fact]
    public async Task A_test_stack_can_compare_with_a_chip_it_cannot_verify_and_still_says_so()
    {
        var api = new FaceApi();
        await using var stack = await StartAsync(postgres, api, compareUnverified: true);
        var ct = TestContext.Current.CancellationToken;
        var issuer = new SyntheticChipIssuer(); // its CSCA is not approved here
        var (home, number) = await TravellerAsync(stack, "NOCHIPRF7", ct);
        var chip = await ChipAsync(home, issuer, number, "dave", ct);
        async Task<JsonElement> TryAsync(string who) => await ReadAsync(await VerifyAsync(home, api.Capture((await OpenAsync(home, ct)).GetProperty("tag").GetString()!, who), chip, ct), ct);

        var stranger = await TryAsync("mallory");
        Assert.Equal("Failed", Evidence(stranger, "FaceMatch").Outcome);
        Assert.NotEqual("Active", stranger.GetProperty("status").GetString());

        var profile = await TryAsync("dave");
        Assert.Equal(("Passed", "regula-face"), Evidence(profile, "FaceMatch"));
        Assert.True(profile.GetProperty("status").GetString() == "Active", profile.ToString());
        Assert.Equal("Unverifiable", profile.GetProperty("documents")[0].GetProperty("chipStatus").GetString());
        Assert.Equal("Inconclusive", Evidence(profile, "ChipPassiveAuthentication").Outcome);
        Assert.Equal("NotChecked", Evidence(profile, "DocumentAuthenticity").Outcome);
    }

    [Fact]
    public async Task Without_a_configured_provider_the_app_is_told_so_and_a_demo_can_accept_both()
    {
        await using var plain = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var (home, _) = await TravellerAsync(plain, "NOCHIPRF5", ct);
        var refused = await home.PostAsync("/api/traveller/profile/identity-capture", null, ct);
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Contains("kyc-not-configured", await refused.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);

        await using var demo = await StartAsync(postgres, new FaceApi(), acceptSimulated: true);
        var (web, _) = await TravellerAsync(demo, "NOCHIPRF6", ct);
        (await web.PostAsJsonAsync("/api/traveller/profile/verify-identity", new { faceToken = $"face-{Guid.NewGuid():N}" }, ct)).EnsureSuccessStatusCode();
        await OpenAsync(web, ct);
    }

    private static byte[] Dg2(string person) => [0x75, 0x20, 0xFF, 0xD8, 0xFF, 0xE0, .. Encoding.ASCII.GetBytes($"synthetic face of {person}")];

    private static async Task<(HttpClient Home, string Number)> TravellerAsync(PilotStack stack, string number, CancellationToken ct)
    {
        var home = stack.Client("home");
        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, stack.Client("simulators"), $"face-{Guid.NewGuid():N}@example.test", ct));
        (await home.PutAsJsonAsync("/api/traveller/profile/personal", new { declaresLatestVisit = true, givenNames = "App", surname = $"Holder{Guid.NewGuid():N}"[..12], dateOfBirth = "1991-03-03", nationality = "KEN" }, ct)).EnsureSuccessStatusCode();
        (await home.PostAsJsonAsync("/api/traveller/profile/documents", new { documentType = "P", issuingCountry = "KEN", number, expiresOn = "2034-01-01" }, ct)).EnsureSuccessStatusCode();
        return (home, number);
    }

    private static async Task<SyntheticChip> ChipAsync(HttpClient home, SyntheticChipIssuer issuer, string number, string person, CancellationToken ct)
    {
        var surname = (await home.GetFromJsonAsync<JsonElement>("/api/traveller/profile", ct)).GetProperty("personal").GetProperty("surname").GetString()!;
        return issuer.Issue("KEN", number, surname.ToUpperInvariant(), "APP", Birth, person, new Dictionary<int, byte[]> { [2] = Dg2(person) });
    }

    private static async Task<JsonElement> OpenAsync(HttpClient home, CancellationToken ct)
    {
        var response = await home.PostAsync("/api/traveller/profile/identity-capture", null, ct);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(ct));
        return await response.Content.ReadFromJsonAsync<JsonElement>(ct);
    }

    private static Task<HttpResponseMessage> VerifyAsync(HttpClient home, string faceToken, SyntheticChip chip, CancellationToken ct) =>
        home.PostAsJsonAsync("/api/traveller/profile/verify-identity", new { faceToken, chip = new { sod = chip.Sod, dataGroups = chip.DataGroups } }, ct);

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response, CancellationToken ct)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(ct));
        return await response.Content.ReadFromJsonAsync<JsonElement>(ct);
    }

    private static async Task RefusedAsync(HttpResponseMessage response, string code, CancellationToken ct)
    {
        var text = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.StatusCode == HttpStatusCode.BadRequest && text.Contains($"\"{code}\"", StringComparison.Ordinal), text);
    }

    private static (string? Outcome, string? Provider) Evidence(JsonElement profile, string kind)
    {
        var latest = profile.GetProperty("evidence").EnumerateArray().Where(e => e.GetProperty("kind").GetString() == kind).MaxBy(e => e.GetProperty("observedAt").GetDateTimeOffset());
        return (latest.GetProperty("outcome").GetString(), latest.GetProperty("provider").GetString());
    }

    /// <summary>The documented server side of Regula Face SDK web service 8 that VNTI uses, with synthetic faces.</summary>
    private sealed class FaceApi
    {
        private static readonly int[] Region = [1, 1, 90, 120];
        private int _matches;

        public ConcurrentDictionary<string, (string Tag, string Person, bool Live)> Sessions { get; } = new();

        public bool Down { get; set; }

        /// <summary>The face found on a picture of a passport page.</summary>
        public byte[]? Face { get; set; }

        public int Matches => _matches;

        /// <summary>What the SDK does on the phone: a finished liveness session under the tag. Returns the app's face token.</summary>
        public string Capture(string tag, string person, bool live = true)
        {
            Assert.InRange(tag.Length, 1, 36); // what the real server's database takes: it answers a longer tag with an error
            var transaction = Guid.NewGuid().ToString();
            Sessions[transaction] = (tag, person, live);
            return $"rgl1.{transaction}.{tag}";
        }

        public void Restore(string token, string person) => Sessions[token.Split('.')[1]] = (token.Split('.')[2], person, true);

        public HttpMessageHandler Handler() => new Server(this);

        private sealed class Server(FaceApi api) : HttpMessageHandler
        {
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                if (api.Down)
                {
                    return new(HttpStatusCode.ServiceUnavailable);
                }

                var path = request.RequestUri!.AbsolutePath;
                if (path == "/api/v2/liveness")
                {
                    var id = Uri.UnescapeDataString(request.RequestUri.Query["?transactionId=".Length..]);
                    if (request.Method == HttpMethod.Delete)
                    {
                        api.Sessions.TryRemove(id, out _);
                        return new(HttpStatusCode.NoContent);
                    }

                    return api.Sessions.TryGetValue(id, out var session)
                        ? new(HttpStatusCode.OK) { Content = JsonContent.Create(new { code = 0, status = session.Live ? 0 : 1, tag = session.Tag, transactionId = id, type = 0 }) }
                        : new(HttpStatusCode.NotFound);
                }

                if (path == "/api/detect")
                {
                    return new(HttpStatusCode.OK) { Content = api.Face is { } face ? JsonContent.Create(new { code = 0, results = new { detections = new[] { new { crop = Convert.ToBase64String(face), roi = Region } } } }) : JsonContent.Create(new { code = 2 }) };
                }

                Assert.Equal("/api/match", path);
                Interlocked.Increment(ref api._matches);
                var images = (await request.Content!.ReadFromJsonAsync<JsonElement>(cancellationToken)).GetProperty("images");
                Assert.Equal((2, 3), (images[0].GetProperty("type").GetInt32(), images[1].GetProperty("type").GetInt32()));
                var portrait = Encoding.ASCII.GetString(Convert.FromBase64String(images[0].GetProperty("data").GetString()!));
                var live = api.Sessions[images[1].GetProperty("livenessTransactionId").GetString()!].Person;
                return new(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(new { code = 0, results = new[] { new { firstIndex = 0, first = 2, secondIndex = 1, second = 3, similarity = portrait.EndsWith($" {live}", StringComparison.Ordinal) ? 0.99958 : 0.0085 } } }),
                };
            }
        }
    }
}
