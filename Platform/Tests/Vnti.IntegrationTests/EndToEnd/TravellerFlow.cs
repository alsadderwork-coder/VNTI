using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>Shared traveller and officer steps for end-to-end tests. Synthetic data only.</summary>
internal static class TravellerFlow
{
    // ADR-063 (walkthrough item 14): the pre-clearance asks no trip questions; purpose, dates and stay belong to trip clearance.
    public static readonly Dictionary<string, string> Answers = new();

    private static readonly Dictionary<string, string> Products = new() { ["JM"] = "JM-PRECLEARANCE", ["TT"] = "TT-PRECLEARANCE" };

    public static async Task<string> RegisterAndSignInAsync(HttpClient home, HttpClient sim, string email, CancellationToken ct)
    {
        (await home.PostAsJsonAsync("/auth/v1/register", new { email, password = PilotStack.Password, displayName = "Synthetic traveller" }, ct)).EnsureSuccessStatusCode();
        var mail = await PilotStack.WaitForAsync(() => sim.GetFromJsonAsync<JsonElement>($"/notifications/v1/messages?to={Uri.EscapeDataString(email)}", ct), m => m.GetArrayLength() > 0, "verification e-mail");
        var code = mail[0].GetProperty("body").GetString()!.Split(' ').First(w => w.Length == 7 && w.EndsWith('.')).TrimEnd('.');
        (await home.PostAsJsonAsync("/auth/v1/verify-email", new { email, code }, ct)).EnsureSuccessStatusCode();
        return await PilotStack.SignInAsync(home, "/auth/v1/login", email, PilotStack.Password);
    }

    public static async Task ActivateProfileAsync(HttpClient home, string givenNames, string surname, string passport, CancellationToken ct, string nationality = "JOR")
    {
        (await home.PutAsJsonAsync("/api/traveller/profile/personal", new { declaresLatestVisit = true, givenNames, surname, dateOfBirth = "1991-03-03", nationality }, ct)).EnsureSuccessStatusCode();
        (await home.PostAsJsonAsync("/api/traveller/profile/documents", new { documentType = "P", issuingCountry = nationality, number = passport, expiresOn = "2034-01-01" }, ct)).EnsureSuccessStatusCode();
        (await home.PostAsJsonAsync("/api/traveller/profile/verify-identity", new { faceToken = $"face-{Guid.NewGuid():N}" }, ct)).EnsureSuccessStatusCode();
        await StateWorkAndContactAsync(home, ct);
    }

    /// <summary>ADR-097: what a home country needs of its own citizen before it approves.</summary>
    public static async Task StateWorkAndContactAsync(HttpClient home, CancellationToken ct)
    {
        (await home.PutAsJsonAsync("/api/traveller/profile/employer", new { employer = new { organisation = "Synthetic Trading Co", role = "2", country = "JAM", status = "employed" } }, ct)).EnsureSuccessStatusCode();
        (await home.PutAsJsonAsync("/api/traveller/profile/contact", new { contact = new { addressLine1 = "1 Sample Street", city = "Sample City", cityNotListed = true, country = "JAM", phone = "+18765550100" } }, ct)).EnsureSuccessStatusCode();
    }

    /// <summary>ADR-086: the identity check a new application or a renewal needs first; before it, the service refuses.</summary>
    public static async Task CheckIdentityAgainAsync(HttpClient home, Func<Task<HttpResponseMessage>> refused, CancellationToken ct)
    {
        var early = await refused();
        Assert.Contains("identity-check-due", await early.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
        Assert.True((await home.GetFromJsonAsync<JsonElement>("/api/traveller/profile", ct)).GetProperty("identityCheckDue").GetBoolean());
        await CheckIdentityAsync(home, ct);
        Assert.False((await home.GetFromJsonAsync<JsonElement>("/api/traveller/profile", ct)).GetProperty("identityCheckDue").GetBoolean());
    }

    public static async Task CheckIdentityAsync(HttpClient home, CancellationToken ct) =>
        (await home.PostAsJsonAsync("/api/traveller/profile/verify-identity", new { faceToken = $"face-{Guid.NewGuid():N}" }, ct)).EnsureSuccessStatusCode();

    /// <returns>The checkout id per destination.</returns>
    /// <summary>
    /// Submits and pays. ADR-049: with several destinations, a traveller from a country that is not a member names a
    /// primary country, which decides first; the others receive their application (and ask for payment) after it
    /// approves. The sample TT product grants automatically, so TT is the default primary.
    /// </summary>
    public static async Task<Dictionary<string, string>> ApplyAndPayAsync(HttpClient home, HttpClient sim, string[] destinations, CancellationToken ct, IReadOnlyDictionary<string, string>? answers = null, string? primary = null, int? payments = null)
    {
        primary ??= destinations.Length > 1 && destinations.Contains("TT") ? "TT" : null;
        var submitted = await home.PostAsJsonAsync("/api/traveller/submissions", new
        {
            consentGiven = true,
            items = destinations.Select(d => new { destination = d, productCode = Products[d], expedited = false, answers = answers ?? Answers, primary = d == primary }).ToArray(),
        }, ct);
        Assert.True(submitted.IsSuccessStatusCode, await submitted.Content.ReadAsStringAsync(ct));
        // ADR-074, amended 22 December 2026: no destination charges at application (fees are paid at trip time as entry
        // rights). A primary country charges its home approval fee to the visitor whose profile it hosts, but the pilot
        // stack seeds no home approval unless the test starts it with CountryPacks; such a test passes the number of payments.
        return await PayInOrderAsync(home, sim, payments ?? 0, ct);
    }

    /// <summary>Pays each application as it asks for payment (ADR-049: the first approver first, then the others), until <paramref name="count"/> are paid.</summary>
    public static async Task<Dictionary<string, string>> PayInOrderAsync(HttpClient home, HttpClient sim, int count, CancellationToken ct)
    {
        var checkouts = new Dictionary<string, string>();
        while (checkouts.Count < count)
        {
            var drafts = await PilotStack.WaitForAsync(
                async () => (await home.GetFromJsonAsync<JsonElement>("/api/traveller/applications", ct)).EnumerateArray().ToList(),
                d => d.Any(x => x.GetProperty("status").GetString() == "PaymentRequired" && !checkouts.ContainsKey(x.GetProperty("destination").GetString()!)),
                "payment required");
            foreach (var draft in drafts.Where(x => x.GetProperty("status").GetString() == "PaymentRequired" && !checkouts.ContainsKey(x.GetProperty("destination").GetString()!)))
            {
                var checkoutId = draft.GetProperty("checkoutUrl").GetString()!.Split('/').Last();
                (await sim.PostAsync($"/payments/v1/checkouts/{checkoutId}/complete?outcome=paid", null, ct)).EnsureSuccessStatusCode();
                checkouts[draft.GetProperty("destination").GetString()!] = checkoutId;
            }
        }

        return checkouts;
    }

    public static Task<List<JsonElement>> WaitForStatusAsync(HttpClient home, string destination, string status, CancellationToken ct) =>
        PilotStack.WaitForAsync(
            async () => (await home.GetFromJsonAsync<JsonElement>("/api/traveller/applications", ct)).EnumerateArray().ToList(),
            d => d.Any(x => x.GetProperty("destination").GetString() == destination && x.GetProperty("status").GetString() == status),
            $"{destination} {status}");

    /// <summary>A trip-style question (ADR-063 removed these from the seeded pre-clearances; tests of answer handling add them back).</summary>
    public static readonly JsonObject PurposeQuestion = new() { ["id"] = "purpose", ["label"] = "Purpose of travel", ["kind"] = "text", ["required"] = true };

    /// <summary>
    /// Publishes version 2 of a country's seeded product with <paramref name="change"/> applied to its definition (two
    /// supervisors), and waits until each given home service mirrors it.
    /// </summary>
    public static async Task PublishVersionAsync(PilotStack stack, string country, Action<JsonNode> change, CancellationToken ct, params HttpClient[] homes)
    {
        var seed = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Data", "Seeds"), $"{country}-*.CountryPack.json").Single();
        var pack = JsonNode.Parse(await File.ReadAllTextAsync(seed, ct))!;
        var definition = pack["definition"]!;
        change(definition);
        var code = pack["productCode"]!.GetValue<string>();
        var lower = country.ToLowerInvariant();
        var first = await SignedInAsync(stack, country, $"supervisor@{lower}.vnti.test");
        var created = await first.PostAsJsonAsync($"/api/countries/{country}/products", new { productCode = code, name = pack["name"]!.GetValue<string>(), definition }, ct);
        if (!created.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(await created.Content.ReadAsStringAsync(ct));
        }

        var id = (await created.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("id").GetGuid();
        (await first.PostAsJsonAsync($"/api/countries/{country}/products/{id}/publish", new { changeNote = "Integration test version" }, ct)).EnsureSuccessStatusCode();
        var second = await SignedInAsync(stack, country, $"supervisor2@{lower}.vnti.test");
        (await second.PostAsync($"/api/countries/{country}/products/{id}/approve", null, ct)).EnsureSuccessStatusCode();
        foreach (var home in homes)
        {
            await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct),
                c => c.EnumerateArray().Any(p => p.GetProperty("productCode").GetString() == code && p.GetProperty("version").GetInt32() == 2), $"{code} version 2 mirrored");
        }
    }

    /// <summary>
    /// ADR-074 as amended (Ahmad, 22 December 2026): only the home country charges at application, and a destination
    /// service with a fee is refused at publication. Payment tests therefore run with the country packs seeded: the
    /// primary country of a visitor (the traveller of these tests) then charges its home approval fee on its case.
    /// </summary>
    public static void CountryPacks(string country, IWebHostBuilder builder)
    {
        builder.UseSetting("Seed:CountryPack", "true");
        builder.UseSetting("Workflow:Connections:national-register:BaseUrl", $"http://simulators/national/v1/{country}/");
        builder.UseSetting("Workflow:AllowedHosts:0", "simulators");
    }

    /// <summary>
    /// Publishes version 2 of a country's seeded home approval (the product that carries the one application fee) with
    /// <paramref name="change"/> applied, approved by a second supervisor.
    /// </summary>
    public static async Task PublishHomeApprovalVersionAsync(PilotStack stack, string country, Action<JsonNode> change, CancellationToken ct)
    {
        var seed = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Data", "Seeds"), $"{country}-*.CountryPack.json").Single();
        var product = JsonNode.Parse(await File.ReadAllTextAsync(seed, ct))!["pack"]!["products"]!.AsArray()
            .Single(p => p!["definition"]!["kind"]?.GetValue<string>() == "homeApproval")!;
        var definition = product["definition"]!;
        change(definition);
        var lower = country.ToLowerInvariant();
        var first = await SignedInAsync(stack, country, $"supervisor@{lower}.vnti.test");
        var created = await first.PostAsJsonAsync($"/api/countries/{country}/products", new { productCode = product["productCode"]!.GetValue<string>(), name = product["name"]!.GetValue<string>(), definition }, ct);
        if (!created.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(await created.Content.ReadAsStringAsync(ct));
        }

        var id = (await created.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("id").GetGuid();
        (await first.PostAsJsonAsync($"/api/countries/{country}/products/{id}/publish", new { changeNote = "Integration test version" }, ct)).EnsureSuccessStatusCode();
        var second = await SignedInAsync(stack, country, $"supervisor2@{lower}.vnti.test");
        (await second.PostAsync($"/api/countries/{country}/products/{id}/approve", null, ct)).EnsureSuccessStatusCode();
    }

    /// <summary>Adds the purpose question to the definition.</summary>
    public static void AddPurpose(JsonNode definition) => definition["questions"]!.AsArray().Add(PurposeQuestion.DeepClone());

    public static async Task<HttpClient> SignedInAsync(PilotStack stack, string node, string email)
    {
        var client = stack.Client(node);
        PilotStack.UseToken(client, await PilotStack.SignInAsync(client, "/auth/v1/login", email, PilotStack.Password));
        return client;
    }
}
