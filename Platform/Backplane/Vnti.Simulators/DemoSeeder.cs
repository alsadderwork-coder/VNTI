using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Vnti.Simulators;

/// <summary>Demo data settings (local stack only, written by the dev secrets tool).</summary>
public sealed class DemoSeedOptions
{
    public bool Enabled { get; set; }

    /// <summary>Number of synthetic travellers (demo01@travellers.vnti.test and on).</summary>
    public int Travellers { get; set; } = 12;

    /// <summary>The synthetic password every demo traveller gets; also listed on the traveller portal's sign-in page.</summary>
    public string TravellerPassword { get; set; } = string.Empty;

    /// <summary>Per destination: an officer account that decides some of the seeded cases, so queues, decisions and the card have content.</summary>
    public Dictionary<string, StaffSignIn> Officers { get; set; } = new(StringComparer.OrdinalIgnoreCase);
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
public sealed partial class DemoSeeder(DemoSeedOptions seed, SimulatorOptions settings, SimulatorState state, IHttpClientFactory clients, ILogger<DemoSeeder> logger) : BackgroundService
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    // Synthetic people: names are common given names and made-up surnames; numbers start DEMO so no simulator trigger fires,
    // except "Watchford", whose surname contains WATCH and shows a possible watchlist match to the officer.
    private static readonly (string Given, string Surname, string Nationality, string Dob)[] People =
    [
        ("Rana", "Haddadin", "JOR", "1988-04-12"),
        ("Omar", "Fathalla", "EGY", "1979-11-02"),
        ("Priya", "Ramanath", "IND", "1992-06-21"),
        ("Bilal", "Qureshan", "PAK", "1985-01-30"),
        ("Maria", "Delacruzo", "PHL", "1990-09-09"),
        ("James", "Whitcombe", "GBR", "1975-03-17"),
        ("Mariam", "Alnuaimy", "ARE", "1994-12-01"),
        ("Chinedu", "Okafore", "NGA", "1983-07-25"),
        ("Achieng", "Odhiambi", "KEN", "1991-02-14"),
        ("Lucas", "Ferreirao", "BRA", "1987-05-05"),
        ("Dewi", "Santosaputri", "IDN", "1996-10-19"),
        ("Emre", "Watchford", "TUR", "1982-08-08"),
    ];

    private static readonly Dictionary<string, string> Products = new(StringComparer.OrdinalIgnoreCase) { ["SA"] = "SA-VISIT-MULTI", ["AE"] = "AE-VISIT-30" };

    public static string Email(int index) => $"demo{index:D2}@travellers.vnti.test";

    public static string DisplayName(int index) => $"{People[(index - 1) % People.Length].Given} {People[(index - 1) % People.Length].Surname} (demo)";

    public int LastRunSeeded { get; private set; }

    public string LastRunStatus { get; private set; } = "not run";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!seed.Enabled || string.IsNullOrEmpty(seed.TravellerPassword))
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

    /// <summary>Waits for the hub and the catalogue, then seeds every traveller that does not exist yet.</summary>
    public async Task<int> RunAsync(CancellationToken ct)
    {
        LastRunStatus = "waiting for the hub and the catalogue";
        var http = clients.CreateClient("nodes");
        var hub = new Uri(settings.HubUrl.TrimEnd('/') + "/");
        var deadline = DateTime.UtcNow.AddMinutes(10);
        while (true)
        {
            try
            {
                var catalogue = await http.GetFromJsonAsync<JsonElement>(new Uri(hub, "catalogue"), ct);
                if (catalogue.ValueKind == JsonValueKind.Array && catalogue.GetArrayLength() >= Products.Count)
                {
                    break;
                }
            }
            catch (HttpRequestException)
            {
            }

            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException("the hub catalogue did not list the pilot products within 10 minutes");
            }

            await Task.Delay(TimeSpan.FromSeconds(5), ct);
        }

        var seeded = 0;
        var forDecision = new List<(int Index, string Destination)>();
        for (var i = 1; i <= seed.Travellers; i++)
        {
            LastRunStatus = $"traveller {i} of {seed.Travellers}";
            var destinations = (i % 3) switch { 0 => new[] { "SA", "AE" }, 1 => ["SA"], _ => ["AE"] };
            if (await SeedTravellerAsync(http, hub, i, destinations, ct))
            {
                seeded++;
                forDecision.AddRange(destinations.Where(d => d == "SA").Select(d => (i, d)));
            }
        }

        // The SA officer grants most new SA cases and refuses one, leaving the rest in the queue.
        if (forDecision.Count > 0 && seed.Officers.TryGetValue("SA", out var officer) && settings.Nodes.TryGetValue("SA", out var node))
        {
            LastRunStatus = "officer decisions";
            await DecideAsync(http, new Uri(node.TrimEnd('/') + "/"), officer, forDecision.Count, ct);
        }

        LastRunSeeded = seeded;
        LastRunStatus = $"done: {seeded} new demo traveller(s)";
        if (logger.IsEnabled(LogLevel.Information))
        {
            logger.LogInformation("Demo data: {Seeded} new traveller(s)", seeded);
        }
        return seeded;
    }

    private async Task<bool> SeedTravellerAsync(HttpClient http, Uri hub, int index, string[] destinations, CancellationToken ct)
    {
        var email = Email(index);
        var person = People[(index - 1) % People.Length];
        if (await SignInAsync(http, new Uri(hub, "auth/v1/login"), email, seed.TravellerPassword, ct) is not null)
        {
            return false;
        }

        await SendAsync(http, HttpMethod.Post, new Uri(hub, "auth/v1/register"), null, new { email, password = seed.TravellerPassword, displayName = DisplayName(index) }, ct);
        var code = await WaitForCodeAsync(email, ct);
        await SendAsync(http, HttpMethod.Post, new Uri(hub, "auth/v1/verify-email"), null, new { email, code }, ct);
        var token = await SignInAsync(http, new Uri(hub, "auth/v1/login"), email, seed.TravellerPassword, ct)
            ?? throw new InvalidOperationException($"{email} could not sign in after registration");

        await SendAsync(http, HttpMethod.Put, new Uri(hub, "api/traveller/profile/personal"), token, new { givenNames = person.Given, surname = person.Surname, dateOfBirth = person.Dob, nationality = person.Nationality }, ct);
        await SendAsync(http, HttpMethod.Post, new Uri(hub, "api/traveller/profile/documents"), token, new { documentType = "P", issuingCountry = person.Nationality, number = $"DEMO{index:D4}{person.Nationality}", expiresOn = "2033-06-30" }, ct);
        await SendAsync(http, HttpMethod.Post, new Uri(hub, "api/traveller/profile/verify-identity"), token, new { faceToken = $"demo-face-{index:D2}" }, ct);
        if (index % 2 == 0)
        {
            await SendAsync(http, HttpMethod.Put, new Uri(hub, "api/traveller/profile/employer"), token, new { employer = new { organisation = $"Synthetic Trading {index:D2}", role = "Sales manager", country = person.Nationality } }, ct);
        }

        var answers = new Dictionary<string, string> { ["purpose"] = index % 2 == 0 ? "Business meetings" : "Tourism", ["arrivalDate"] = DateTime.UtcNow.AddDays(30 + index).ToString("yyyy-MM-dd"), ["stayDays"] = (7 + index).ToString(System.Globalization.CultureInfo.InvariantCulture), ["funds"] = (4000 + (index * 250)).ToString(System.Globalization.CultureInfo.InvariantCulture) };
        // Only SA-VISIT-MULTI offers expedited processing in the pilot seed; AE-VISIT-30 does not.
        await SendAsync(http, HttpMethod.Post, new Uri(hub, "api/traveller/submissions"), token, new
        {
            consentGiven = true,
            items = destinations.Select(d => new { destination = d, productCode = Products[d], expedited = d == "SA" && index % 5 == 0, priority = index % 4 == 0, answers }).ToArray(),
        }, ct);

        // Travellers 6 and 11 leave the fee unpaid, to show the payment step (12, Watchford, pays and reaches the officer).
        if (index is 6 or 11)
        {
            return true;
        }

        var deadline = DateTime.UtcNow.AddMinutes(2);
        var paid = new HashSet<string>();
        while (paid.Count < destinations.Length && DateTime.UtcNow < deadline)
        {
            var drafts = await GetAsync(http, new Uri(hub, "api/traveller/applications"), token, ct);
            foreach (var draft in drafts.EnumerateArray().Where(d => d.GetProperty("status").GetString() == "PaymentRequired" && d.GetProperty("checkoutUrl").ValueKind == JsonValueKind.String))
            {
                var checkoutId = draft.GetProperty("checkoutUrl").GetString()!.Split('/').Last();
                if (paid.Add(draft.GetProperty("destination").GetString()!))
                {
                    await Payments.CompleteAsync(checkoutId, true, state, settings, clients, Json);
                }
            }

            await Task.Delay(TimeSpan.FromSeconds(1), ct);
        }

        return true;
    }

    private async Task DecideAsync(HttpClient http, Uri node, StaffSignIn officer, int expected, CancellationToken ct)
    {
        var token = await SignInAsync(http, new Uri(node, "auth/v1/login"), officer.Email, officer.Password, ct);
        if (token is null)
        {
            logger.LogWarning("Demo data: the SA officer could not sign in; cases stay in the queue");
            return;
        }

        var deadline = DateTime.UtcNow.AddMinutes(3);
        JsonElement queue;
        do
        {
            queue = await GetAsync(http, new Uri(node, "api/countries/SA/applications?status=UnderReview"), token, ct);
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
            await SendAsync(http, HttpMethod.Post, new Uri(node, $"api/countries/SA/applications/{id}/claim"), token, null, ct);
            var refuse = n == 1;
            await SendAsync(http, HttpMethod.Post, new Uri(node, $"api/countries/SA/applications/{id}/decision"), token, new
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
