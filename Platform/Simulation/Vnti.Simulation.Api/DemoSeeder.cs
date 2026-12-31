using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Vnti.Simulation.Api;

/// <summary>Demo data settings (local stack only, written by the dev secrets tool).</summary>
public sealed class DemoSeedOptions
{
    public bool Enabled { get; set; }

    /// <summary>
    /// Create the travellers on their own after start. The compose file sets it from VNTI_DEMO_TRAVELLERS: off on the
    /// local stack, on for the hosted demo. When off, the button on /seed still creates them.
    /// </summary>
    public bool AtStartup { get; set; } = true;

    /// <summary>Number of synthetic travellers (demo01@travellers.vnti.test and on).</summary>
    public int Travellers { get; set; } = 12;

    /// <summary>After a payment, how long to watch for another fee to come due before moving to the next traveller.</summary>
    public int QuietSeconds { get; set; } = 20;

    /// <summary>The synthetic password every demo traveller gets; also listed on the traveller portal's sign-in page.</summary>
    public string TravellerPassword { get; set; } = string.Empty;

    /// <summary>Per destination: an officer account that decides some of the seeded cases, so queues, decisions and the card have content.</summary>
    public Dictionary<string, StaffSignIn> Officers { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Member countries in the order the dev secrets tool generated them; demo traveller n belongs to the home service n mod count (ADR-031).</summary>
    public string Countries { get; set; } = "JM,TT";

    public IReadOnlyList<string> CountryList => Countries.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(c => c.ToUpperInvariant()).ToList();

    /// <summary>
    /// The home service of demo traveller <paramref name="index"/>: a national of a member in the stack belongs to that
    /// member's home (ADR-031: member nationals are refused elsewhere); everyone else takes the countries in turn. The
    /// dev secrets tool uses the same rule for the sign-in page lists (Vnti.Admin DevSetup/DemoData.cs).
    /// </summary>
    public string HomeOf(int index)
    {
        var nationality = DemoSeeder.Nationalities[(index - 1) % DemoSeeder.Nationalities.Count];
        return DemoSeeder.MemberOf.TryGetValue(nationality, out var own) && CountryList.Contains(own) ? own : CountryList[(index - 1) % CountryList.Count];
    }

    /// <summary>
    /// The destinations demo traveller <paramref name="index"/> applies to: JM, TT or both. A member's national never
    /// names their own country (it approves first by itself). Everyone else must include the country that holds their
    /// profile, which decides first (ADR-051).
    /// </summary>
    public IReadOnlyList<string> DestinationsOf(int index)
    {
        string[] pilots = (index % 3) switch { 0 => ["JM", "TT"], 1 => ["JM"], _ => ["TT"] };
        var home = HomeOf(index);
        var nationality = DemoSeeder.Nationalities[(index - 1) % DemoSeeder.Nationalities.Count];
        if (DemoSeeder.MemberOf.TryGetValue(nationality, out var own) && CountryList.Contains(own))
        {
            return [.. pilots.Where(d => d != own).DefaultIfEmpty(own == "JM" ? "TT" : "JM")];
        }

        return pilots.Contains(home) ? pilots : [home, .. pilots];
    }
}

public sealed class StaffSignIn
{
    public string Email { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
}

/// <summary>
/// Seeds demo data through the platform's own public APIs, as AMAN's transaction seeder fills a test port: synthetic
/// travellers register, verify their e-mail (code read from this simulator's mailbox), build a profile, apply to one or both
/// pilot destinations and pay; some cases are then granted or refused by the destination's officer, the rest wait in the
/// queue. Going through the APIs keeps every rule (encryption, consent, federation, audit) in force. It is idempotent:
/// a traveller whose account already signs in is skipped. Synthetic data only; never point this at a real deployment.
/// </summary>
public sealed partial class DemoSeeder(DemoSeedOptions seed, SimulatorOptions settings, SimulatorState state, IHttpClientFactory clients, CivilRegisterOptions register, ICivilRegisterStore registerStore, ILogger<DemoSeeder> logger) : BackgroundService
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    // Synthetic people: names are common given names and made-up surnames; numbers start DEMO so no simulator trigger fires,
    // except "Watchford", whose surname contains WATCH and shows a possible watchlist match to the officer.
    // Member nationals (JAM, TTO, JOR) belong to their own country's home service; everyone else takes the homes in turn and
    // is a non-member national who visited that member last (ADR-030). See DemoSeedOptions.HomeOf.
    internal static readonly (string Given, string Surname, string Nationality, string Dob)[] People =
    [
        ("Andre", "Campbellton", "JAM", "1986-02-03"),
        ("Omar", "Fathalla", "EGY", "1979-11-02"),
        ("Priya", "Ramanath", "IND", "1992-06-21"),
        ("Bilal", "Qureshan", "PAK", "1985-01-30"),
        ("Maria", "Delacruzo", "PHL", "1990-09-09"),
        ("Rana", "Haddadin", "JOR", "1988-04-12"),
        ("Chinedu", "Okafore", "NGA", "1983-07-25"),
        ("Kavita", "Ramdeenath", "TTO", "1994-12-01"),
        ("Achieng", "Odhiambi", "KEN", "1991-02-14"),
        // Syria: a non-member nationality for the integration path (Ahmad, 17 Dec 2026).
        ("Lina", "Khatibeh", "SYR", "1993-03-17"),
        ("Dewi", "Santosaputri", "IDN", "1996-10-19"),
        ("Emre", "Watchford", "TUR", "1982-08-08"),
    ];

    /// <summary>ADR-053: every member country publishes one pre-clearance service.</summary>
    private static string ProductOf(string country) => $"{country}-PRECLEARANCE";

    /// <summary>The demo member countries by nationality (Vnti.Admin DevSetup/DemoCountries.cs): their nationals belong to their own home and do not apply to their own country.</summary>
    public static readonly IReadOnlyDictionary<string, string> MemberOf = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["JAM"] = "JM", ["TTO"] = "TT", ["BRB"] = "BB", ["GUY"] = "GY", ["BHS"] = "BS", ["HTI"] = "HT", ["SUR"] = "SR", ["BLZ"] = "BZ", ["JOR"] = "JO",
        ["KEN"] = "KE", ["RWA"] = "RW", ["UGA"] = "UG", ["GHA"] = "GH", ["NGA"] = "NG", ["SEN"] = "SN", ["CIV"] = "CI", ["AGO"] = "AO", ["ZMB"] = "ZM", ["ZAF"] = "ZA",
    };

    /// <summary>The demo travellers' nationalities in order; the dev secrets tool keeps the same list for the sign-in pages.</summary>
    public static IReadOnlyList<string> Nationalities => [.. People.Select(p => p.Nationality)];

    public static string Email(int index) => $"demo{index:D2}@travellers.vnti.test";

    public static string DisplayName(int index) => $"{People[(index - 1) % People.Length].Given} {People[(index - 1) % People.Length].Surname} (demo)";

    public int LastRunSeeded { get; private set; }

    public string LastRunStatus { get; private set; } = "not run";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!seed.Enabled || !seed.AtStartup || string.IsNullOrEmpty(seed.TravellerPassword))
        {
            return;
        }

        try
        {
            await RunAsync(stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        catch (Exception e)
        {
            LastRunStatus = $"failed: {e.Message}";
            logger.LogWarning(e, "Demo data seeding stopped");
        }
    }

    /// <summary>Waits for every home service's catalogue, then seeds every traveller that does not exist yet.</summary>
    public async Task<int> RunAsync(CancellationToken ct)
    {
        LastRunStatus = "waiting for the home services and their catalogues";
        var http = clients.CreateClient("nodes");
        var homes = new Dictionary<string, Uri>(StringComparer.OrdinalIgnoreCase);
        foreach (var country in seed.CountryList)
        {
            homes[country] = settings.Homes.TryGetValue(country, out var url)
                ? new Uri(url.TrimEnd('/') + "/")
                : throw new InvalidOperationException($"no home service configured for {country} (Simulator:Homes:{country})");
            await WaitForCatalogueAsync(http, homes[country], [.. new[] { "JM", "TT", country }.Distinct().Select(ProductOf)], ct);
        }

        var seeded = 0;
        var failed = 0;
        var forDecision = new List<(int Index, string Destination)>();
        for (var i = 1; i <= seed.Travellers; i++)
        {
            LastRunStatus = $"traveller {i} of {seed.Travellers}";
            var destinations = seed.DestinationsOf(i);
            try
            {
                if (await SeedTravellerAsync(http, homes[seed.HomeOf(i)], i, destinations, ct))
                {
                    seeded++;
                    forDecision.AddRange(destinations.Where(d => d == "JM").Select(d => (i, d)));
                }
            }
            catch (Exception e) when (e is HttpRequestException or TimeoutException or InvalidOperationException)
            {
                // One traveller the platform refuses does not keep the others from being created.
                failed++;
                logger.LogWarning(e, "Demo data: traveller {Index} was not completed", i);
            }
        }

        // The JM officer grants most new JM cases and refuses one, leaving the rest in the queue.
        if (forDecision.Count > 0 && seed.Officers.TryGetValue("JM", out var officer) && settings.Nodes.TryGetValue("JM", out var node))
        {
            LastRunStatus = "officer decisions";
            await DecideAsync(http, new Uri(node.TrimEnd('/') + "/"), officer, forDecision.Count, ct);
        }

        LastRunSeeded = seeded;
        LastRunStatus = $"done: {seeded} new demo traveller(s)" + (failed > 0 ? $", {failed} not completed (see the simulators' log)" : string.Empty);
        if (logger.IsEnabled(LogLevel.Information))
        {
            logger.LogInformation("Demo data: {Seeded} new traveller(s)", seeded);
        }
        return seeded;
    }

    private async Task<bool> SeedTravellerAsync(HttpClient http, Uri home, int index, IReadOnlyList<string> destinations, CancellationToken ct)
    {
        var email = Email(index);
        var person = People[(index - 1) % People.Length];
        if (await SignInAsync(http, new Uri(home, "auth/v1/login"), email, seed.TravellerPassword, ct) is not null)
        {
            return false;
        }

        await SendAsync(http, HttpMethod.Post, new Uri(home, "auth/v1/register"), null, new { email, password = seed.TravellerPassword, displayName = DisplayName(index) }, ct);
        var code = await WaitForCodeAsync(email, ct);
        await SendAsync(http, HttpMethod.Post, new Uri(home, "auth/v1/verify-email"), null, new { email, code }, ct);
        var token = await SignInAsync(http, new Uri(home, "auth/v1/login"), email, seed.TravellerPassword, ct)
            ?? throw new InvalidOperationException($"{email} could not sign in after registration");

        // Non-member nationals declare that this home's country is the member they visited last (ADR-030); no proof is asked.
        await SendAsync(http, HttpMethod.Put, new Uri(home, "api/traveller/profile/personal"), token, new { givenNames = person.Given, surname = person.Surname, dateOfBirth = person.Dob, nationality = person.Nationality, declaresLatestVisit = !(MemberOf.TryGetValue(person.Nationality, out var memberHome) && seed.CountryList.Contains(memberHome)) }, ct);
        var passport = $"DEMO{index:D4}{person.Nationality}";
        if (register.Enabled && string.Equals(register.Country, person.Nationality, StringComparison.Ordinal))
        {
            // ADR-050: the simulated civil register knows its own synthetic demo nationals, so their KYC passes.
            await registerStore.AddAsync(CivilRegisterEndpoints.Synthetic(person.Given, person.Surname, DateOnly.Parse(person.Dob, System.Globalization.CultureInfo.InvariantCulture), passport, new DateOnly(2033, 6, 30), DateTimeOffset.UtcNow), null, null, ct);
        }

        await SendAsync(http, HttpMethod.Post, new Uri(home, "api/traveller/profile/documents"), token, new { documentType = "P", issuingCountry = person.Nationality, number = passport, expiresOn = "2033-06-30" }, ct);
        await SendAsync(http, HttpMethod.Post, new Uri(home, "api/traveller/profile/verify-identity"), token, new { faceToken = $"demo-face-{index:D2}" }, ct);
        // ADR-097: the home country asks for employment, address and phone before its citizen applies.
        await SendAsync(http, HttpMethod.Put, new Uri(home, "api/traveller/profile/employer"), token, new
        {
            employer = index % 2 == 0
                ? new { organisation = $"Synthetic Trading {index:D2}", role = "Sales manager", country = person.Nationality, status = "employed" }
                : new { organisation = "", role = "", country = person.Nationality, status = "student" },
        }, ct);
        await SendAsync(http, HttpMethod.Put, new Uri(home, "api/traveller/profile/contact"), token, new { contact = new { addressLine1 = $"{index} Sample Street", city = "Sample City", cityNotListed = true, country = person.Nationality, phone = $"+187655501{index:D2}" } }, ct);

        var answers = new Dictionary<string, string> { ["purpose"] = index % 2 == 0 ? "Business meetings" : "Tourism", ["arrivalDate"] = DateTime.UtcNow.AddDays(30 + index).ToString("yyyy-MM-dd"), ["stayDays"] = (7 + index).ToString(System.Globalization.CultureInfo.InvariantCulture), ["funds"] = (4000 + (index * 250)).ToString(System.Globalization.CultureInfo.InvariantCulture) };
        // The documents the home country's own approval requires (Jordan: a bank statement), as synthetic files.
        var firstApproval = await GetAsync(http, new Uri(home, "api/traveller/submissions/first-approval"), token, ct);
        if (firstApproval.TryGetProperty("publication", out var publication) && publication.ValueKind == JsonValueKind.Object
            && publication.TryGetProperty("attachments", out var documents) && documents.ValueKind == JsonValueKind.Array)
        {
            foreach (var required in documents.EnumerateArray().Where(d => d.GetProperty("required").GetBoolean()).Select(d => d.GetProperty("code").GetString()))
            {
                await SendAsync(http, HttpMethod.Post, new Uri(home, "api/traveller/attachments"), token, new { destination = "*", productCode = "*", requirementCode = required, fileName = $"{required}.pdf", mediaType = "application/pdf", contentBase64 = Convert.ToBase64String("%PDF-1.4\n% synthetic demo document\n%%EOF\n"u8) }, ct);
            }
        }

        // No seeded destination service offers expedited processing (ADR-074), so none is asked for.
        await SendAsync(http, HttpMethod.Post, new Uri(home, "api/traveller/submissions"), token, new
        {
            consentGiven = true,
            items = destinations.Select(d => new { destination = d, productCode = ProductOf(d), expedited = false, priority = index % 4 == 0, answers }).ToArray(),
        }, ct);

        // Travellers 6 and 11 leave the fee unpaid, to show the payment step (12, Watchford, pays and reaches the officer).
        if (index is 6 or 11)
        {
            return true;
        }

        // ADR-074: the first approving country asks for the application fee; a destination with its own fee (TT) asks
        // only after that approval, and a free one never asks. So pay what comes due, and stop once every application is
        // past payment or nothing new came due for a while (an officer has to decide first).
        var quiet = TimeSpan.FromSeconds(seed.QuietSeconds);
        var deadline = DateTime.UtcNow.AddMinutes(2);
        var lastPayment = DateTime.UtcNow;
        var paid = new HashSet<string>();
        while (DateTime.UtcNow < deadline)
        {
            var drafts = await GetAsync(http, new Uri(home, "api/traveller/applications"), token, ct);
            foreach (var draft in drafts.EnumerateArray().Where(d => d.GetProperty("status").GetString() == "PaymentRequired" && d.GetProperty("checkoutUrl").ValueKind == JsonValueKind.String))
            {
                var checkoutId = draft.GetProperty("checkoutUrl").GetString()!.Split('/').Last();
                if (paid.Add(checkoutId))
                {
                    await Payments.CompleteAsync(checkoutId, true, state, settings, clients, Json);
                    lastPayment = DateTime.UtcNow;
                }
            }

            var pending = drafts.EnumerateArray().Any(d => d.GetProperty("status").GetString() is "Draft" or "Submitting" or "Submitted" or "PaymentRequired" or "WaitingForApproval");
            if (!pending || (paid.Count > 0 && DateTime.UtcNow - lastPayment > quiet))
            {
                break;
            }

            await Task.Delay(TimeSpan.FromSeconds(1), ct);
        }

        return true;
    }

    private static async Task WaitForCatalogueAsync(HttpClient http, Uri home, IReadOnlyList<string> products, CancellationToken ct)
    {
        var deadline = DateTime.UtcNow.AddMinutes(10);
        while (true)
        {
            try
            {
                var catalogue = await http.GetFromJsonAsync<JsonElement>(new Uri(home, "catalogue"), ct);
                if (catalogue.ValueKind == JsonValueKind.Array && products.All(p => catalogue.EnumerateArray().Any(e => e.GetProperty("productCode").GetString() == p)))
                {
                    return;
                }
            }
            catch (HttpRequestException)
            {
            }

            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException($"the catalogue of {home} did not list {string.Join(", ", products)} within 10 minutes");
            }

            await Task.Delay(TimeSpan.FromSeconds(5), ct);
        }
    }

    private async Task DecideAsync(HttpClient http, Uri node, StaffSignIn officer, int expected, CancellationToken ct)
    {
        var token = await SignInAsync(http, new Uri(node, "auth/v1/login"), officer.Email, officer.Password, ct);
        if (token is null)
        {
            logger.LogWarning("Demo data: the JM officer could not sign in; cases stay in the queue");
            return;
        }

        var deadline = DateTime.UtcNow.AddMinutes(3);
        JsonElement queue;
        do
        {
            queue = await GetAsync(http, new Uri(node, "api/countries/JM/applications?status=UnderReview"), token, ct);
            if (queue.GetArrayLength() >= Math.Max(1, expected - 2))
            {
                break;
            }

            await Task.Delay(TimeSpan.FromSeconds(2), ct);
        }
        while (DateTime.UtcNow < deadline);

        var cases = queue.EnumerateArray().Where(c => c.GetProperty("applicantName").GetString()?.Contains("WATCHFORD", StringComparison.OrdinalIgnoreCase) != true).ToList();
        for (var n = 0; n < cases.Count; n++)
        {
            // Leave the last two for the officer to try; refuse one, grant the rest.
            if (n >= cases.Count - 2)
            {
                break;
            }

            var id = cases[n].GetProperty("id").GetGuid();
            await SendAsync(http, HttpMethod.Post, new Uri(node, $"api/countries/JM/applications/{id}/claim"), token, null, ct);
            var refuse = n == 1;
            await SendAsync(http, HttpMethod.Post, new Uri(node, $"api/countries/JM/applications/{id}/decision"), token, new
            {
                outcome = refuse ? "Refuse" : "Grant",
                reasonCode = refuse ? "insufficient-funds" : "criteria-met",
                reasonText = refuse ? "Demo data: funds for the stay were not shown." : null,
            }, ct);
        }
    }

    private async Task<string> WaitForCodeAsync(string email, CancellationToken ct)
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);
        while (DateTime.UtcNow < deadline)
        {
            var message = state.Mailbox.Where(m => string.Equals(m.To, email, StringComparison.OrdinalIgnoreCase)).LastOrDefault();
            if (message is not null && SixDigits().Match(message.Body) is { Success: true } match)
            {
                return match.Value;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(300), ct);
        }

        throw new TimeoutException($"no verification code for {email}");
    }

    private static async Task<string?> SignInAsync(HttpClient http, Uri uri, string email, string password, CancellationToken ct)
    {
        using var response = await SendRawAsync(http, HttpMethod.Post, uri, null, new { email, password }, ct);
        if (!response.IsSuccessStatusCode)
        {
            return null;
        }

        var body = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        return body.GetProperty("accessToken").GetString();
    }

    private static async Task<JsonElement> GetAsync(HttpClient http, Uri uri, string token, CancellationToken ct)
    {
        using var response = await SendRawAsync(http, HttpMethod.Get, uri, token, null, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<JsonElement>(ct);
    }

    private static async Task SendAsync(HttpClient http, HttpMethod method, Uri uri, string? token, object? body, CancellationToken ct)
    {
        using var response = await SendRawAsync(http, method, uri, token, body, ct);
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException($"{method} {uri.AbsolutePath} answered {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync(ct)}");
        }
    }

    /// <summary>Sign-in endpoints are rate limited per client; on 429 wait for the window and try again.</summary>
    private static async Task<HttpResponseMessage> SendRawAsync(HttpClient http, HttpMethod method, Uri uri, string? token, object? body, CancellationToken ct)
    {
        for (var attempt = 0; ; attempt++)
        {
            using var request = new HttpRequestMessage(method, uri);
            if (token is not null)
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            }

            if (body is not null)
            {
                request.Content = JsonContent.Create(body, options: Json);
            }

            var response = await http.SendAsync(request, ct);
            if (response.StatusCode != HttpStatusCode.TooManyRequests || attempt >= 5)
            {
                return response;
            }

            var wait = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(61);
            response.Dispose();
            await Task.Delay(wait, ct);
        }
    }

    [GeneratedRegex(@"\b\d{6}\b")]
    private static partial Regex SixDigits();
}
