using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Vnti.Simulation.Api;

/// <summary>The simulated national ETA or eVisa system's side of the link (ADR-033 R2). Synthetic only.</summary>
public static class NationalSystem
{
    public static string Reference(string country, string number) => $"NAT-{country.ToUpperInvariant()}-{number}";

    /// <summary>Revokes (or suspends) a national record and tells the destination's node with a signed callback.</summary>
    public static async Task<IResult> RevokeAsync(string country, string number, NationalRevokeRequest request, SimulatorState state, SimulatorOptions settings, IHttpClientFactory clients, JsonSerializerOptions json) =>
        (await RevokeDeliveryAsync(country, number, request, state, settings, clients, json)).ToResult();

    /// <summary>
    /// Sends the signed revocation and, once the node accepts it, marks the national system's own copy of the record, as the
    /// national system is the one that revoked it.
    /// </summary>
    public static async Task<Delivery> RevokeDeliveryAsync(string country, string number, NationalRevokeRequest request, SimulatorState state, SimulatorOptions settings, IHttpClientFactory clients, JsonSerializerOptions json)
    {
        var code = country.ToUpperInvariant();
        if (!settings.TryGetIntegration(code, out var baseUrl) || !settings.WebhookSecrets.TryGetValue(code, out var secret))
        {
            return Delivery.UnknownCountry;
        }

        var body = JsonSerializer.Serialize(new { reference = Reference(code, number), status = request.Status ?? "revoked", reason = request.Reason }, json);
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        var signature = Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"national.{timestamp}.{body}")));
        using var message = new HttpRequestMessage(HttpMethod.Post, new Uri(new Uri(baseUrl), "national/v1/revocations")) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        message.Headers.Add("X-Vnti-Signature", $"t={timestamp},v1={signature}");
        using var response = await clients.CreateClient("nodes").SendAsync(message);
        var delivery = new Delivery((int)response.StatusCode, await response.Content.ReadAsStringAsync());
        if (delivery.Accepted && state.NationalAuthorisations.TryGetValue($"{code}/{number}", out var record))
        {
            state.NationalAuthorisations[$"{code}/{number}"] = record with { Status = request.Status ?? "revoked" };
        }

        return delivery;
    }
}

/// <summary>ADR-093: the question about unpaid fines: the passport and date of birth of the person who travels.</summary>
public sealed record NationalFinesRequest(string? DocumentNumber, string? IssuingCountry, string? DateOfBirth);

/// <summary>What a workflow HTTP step sends to the simulated national register (ADR-042 seed packs): case references and nationality only.</summary>
public sealed record NationalCaseRequest(string? ApplicationNumber, string? Nationality);

/// <summary>
/// Simulated national register answers for the country seed packs (ADR-042). Every answer is synthetic and derived
/// only from the application number and nationality, so a demo run is repeatable. The rule tables mirror the public
/// sources named in each seed pack and are not authoritative.
/// </summary>
public static class NationalRegister
{
    /// <summary>CARICOM members (alpha-3). Haiti is a member but is visa-restricted almost everywhere, so callers decide separately.</summary>
    private static readonly HashSet<string> Caricom = ["ATG", "BHS", "BRB", "BLZ", "DMA", "GRD", "GUY", "HTI", "JAM", "KNA", "LCA", "VCT", "SUR", "TTO", "MSR"];

    /// <summary>The four-country full free movement regime from 1 October 2025 (Government of Belize press release PR184-25).</summary>
    private static readonly HashSet<string> FullFreeMovement = ["BRB", "BLZ", "DMA", "VCT"];

    /// <summary>Previous travel band: regular (earlier compliant entries), first (no record) or review (an earlier overstay).</summary>
    public static object History(string country, NationalCaseRequest request)
    {
        var bucket = Bucket(request.ApplicationNumber);
        var band = bucket < 60 ? "regular" : bucket < 90 ? "first" : "review";
        return new
        {
            country = country.ToUpperInvariant(),
            band,
            previousEntries = band == "first" ? 0 : 1 + (bucket % 6),
            overstays = band == "review" ? 1 : 0,
            source = "simulated national movement register",
        };
    }

    /// <summary>Suriname-style prepaid entry fee (USD 50 from 15 May 2024, gov.sr notice of 27 March 2024); CARICOM exemption as reported, unverified.</summary>
    public static object EntryFee(string country, NationalCaseRequest request)
    {
        var nationality = request.Nationality?.ToUpperInvariant() ?? string.Empty;
        var exempt = Caricom.Contains(nationality) && nationality != "HTI";
        return new
        {
            country = country.ToUpperInvariant(),
            status = exempt ? "exempt" : "paid",
            voucher = exempt ? null : $"SIM-EF-{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(request.ApplicationNumber ?? string.Empty)))[..8]}",
            amount = exempt ? 0 : 50,
            currency = "USD",
        };
    }

    /// <summary>Whether the nationality is in the four-country full free movement regime, for the destinations that are in it.</summary>
    public static object FreeMovement(string country, NationalCaseRequest request)
    {
        var destination = country.ToUpperInvariant();
        var nationality = request.Nationality?.ToUpperInvariant() ?? string.Empty;
        var eligible = destination is "BB" or "BZ" && FullFreeMovement.Contains(nationality);
        return new { country = destination, eligible, regime = eligible ? "caricom-full-free-movement" : "none", stay = eligible ? "indefinite" : null };
    }

    /// <summary>The destination's online arrival card: required, or already on file for half of the applications.</summary>
    public static object ArrivalCard(string country, NationalCaseRequest request) =>
        new { country = country.ToUpperInvariant(), status = Bucket(request.ApplicationNumber) % 2 == 0 ? "submitted" : "required" };

    /// <summary>Unpaid fines, synthetic: a passport number that ends in 7 has one, every other has none.</summary>
    public static object UnpaidFines(string country, NationalFinesRequest request)
    {
        var number = request.DocumentNumber?.Trim().ToUpperInvariant() ?? string.Empty;
        return number.EndsWith('7')
            ? new { unpaid = true, amount = (decimal?)100, currency = "USD", reference = $"SIM-FINE-{country.ToUpperInvariant()}-{Bucket(number):D2}" }
            : new { unpaid = false, amount = (decimal?)null, currency = (string)null!, reference = (string)null! };
    }

    private static int Bucket(string? value)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(value ?? string.Empty));
        return hash[0] % 100;
    }
}
