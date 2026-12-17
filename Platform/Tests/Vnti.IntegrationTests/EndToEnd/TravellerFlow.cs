using System.Net.Http.Json;
using System.Text.Json;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>Shared traveller and officer steps for end-to-end tests. Synthetic data only.</summary>
internal static class TravellerFlow
{
    public static readonly Dictionary<string, string> Answers = new() { ["purpose"] = "Tourism", ["arrivalDate"] = "2027-05-01", ["stayDays"] = "10", ["funds"] = "5000" };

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
    }

    /// <returns>The checkout id per destination.</returns>
    /// <summary>
    /// Submits and pays. ADR-049: with several destinations, a traveller from a country that is not a member names a
    /// primary country, which decides first; the others receive their application (and ask for payment) after it
    /// approves. The sample TT product grants automatically, so TT is the default primary.
    /// </summary>
    public static async Task<Dictionary<string, string>> ApplyAndPayAsync(HttpClient home, HttpClient sim, string[] destinations, CancellationToken ct, IReadOnlyDictionary<string, string>? answers = null, string? primary = null)
    {
        primary ??= destinations.Length > 1 && destinations.Contains("TT") ? "TT" : null;
        (await home.PostAsJsonAsync("/api/traveller/submissions", new
        {
            consentGiven = true,
            items = destinations.Select(d => new { destination = d, productCode = Products[d], expedited = false, answers = answers ?? Answers, primary = d == primary }).ToArray(),
        }, ct)).EnsureSuccessStatusCode();
        return await PayInOrderAsync(home, sim, destinations.Length, ct);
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

    public static async Task<HttpClient> SignedInAsync(PilotStack stack, string node, string email)
    {
        var client = stack.Client(node);
        PilotStack.UseToken(client, await PilotStack.SignInAsync(client, "/auth/v1/login", email, PilotStack.Password));
        return client;
    }
}
