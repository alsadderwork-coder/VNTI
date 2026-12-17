using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Vnti.Simulation.Api;

public sealed record CrossingRequest(string DocumentNumber, string IssuingCountry, string Direction, DateTimeOffset? At = null, string? Checkpoint = null, string? EventId = null, string? CorrectsEventId = null, bool Reversal = false, string? TimeZone = null);

public sealed record AirlineRequest(string DocumentNumber, string IssuingCountry, string Flight, string EventType, DateTimeOffset? At = null, string? EventId = null);

public sealed record BookingRequest(string DocumentNumber, string IssuingCountry, DateOnly ExpectedArrival, DateOnly? ExpectedDeparture = null, string? Flight = null, string? RecordId = null);

/// <summary>
/// Synthetic national border system and carrier feeds (FR-MOV). Each call signs a feed to the node
/// with the node's pilot integration secret ("movement." HMAC domain). Event ids may be repeated to
/// show idempotent ingestion; a correction or reversal names the event it replaces.
/// </summary>
public static class MovementFeeds
{
    public static async Task<IResult> CrossingAsync(string country, CrossingRequest request, SimulatorOptions settings, IHttpClientFactory clients, JsonSerializerOptions json) =>
        (await CrossingDeliveryAsync(country, request, settings, clients, json)).ToResult();

    public static async Task<IResult> AirlineAsync(string country, AirlineRequest request, SimulatorOptions settings, IHttpClientFactory clients, JsonSerializerOptions json) =>
        (await AirlineDeliveryAsync(country, request, settings, clients, json)).ToResult();

    public static async Task<IResult> BookingAsync(string country, BookingRequest request, SimulatorOptions settings, IHttpClientFactory clients, JsonSerializerOptions json) =>
        (await BookingDeliveryAsync(country, request, settings, clients, json)).ToResult();

    public static Task<Delivery> CrossingDeliveryAsync(string country, CrossingRequest request, SimulatorOptions settings, IHttpClientFactory clients, JsonSerializerOptions json) =>
        SendAsync(country, "movement/v1/border-events", new
        {
            source = $"border-system-{country.ToLowerInvariant()}",
            sourceEventId = request.EventId ?? $"bx-{Guid.NewGuid():N}"[..20],
            direction = request.Direction,
            eventTime = request.At ?? DateTimeOffset.UtcNow,
            sourceTimeZone = request.TimeZone ?? "America/Jamaica",
            checkpoint = request.Checkpoint ?? "SYNTHETIC-AIRPORT-1",
            documentNumber = request.DocumentNumber,
            issuingCountry = request.IssuingCountry,
            identityVerificationRef = $"egate-{Guid.NewGuid():N}"[..16],
            correctsSourceEventId = request.CorrectsEventId,
            reversal = request.Reversal,
        }, settings, clients, json);

    public static Task<Delivery> AirlineDeliveryAsync(string country, AirlineRequest request, SimulatorOptions settings, IHttpClientFactory clients, JsonSerializerOptions json) =>
        SendAsync(country, "movement/v1/airline-events", new
        {
            source = "carrier-api-synthetic",
            sourceEventId = request.EventId ?? $"api-{Guid.NewGuid():N}"[..20],
            flight = request.Flight,
            eventType = request.EventType,
            eventTime = request.At ?? DateTimeOffset.UtcNow,
            documentNumber = request.DocumentNumber,
            issuingCountry = request.IssuingCountry,
        }, settings, clients, json);

    public static Task<Delivery> BookingDeliveryAsync(string country, BookingRequest request, SimulatorOptions settings, IHttpClientFactory clients, JsonSerializerOptions json) =>
        SendAsync(country, "movement/v1/bookings", new
        {
            source = "pnr-synthetic",
            sourceRecordId = request.RecordId ?? $"pnr-{Guid.NewGuid():N}"[..20],
            bookingReference = $"SYN{Random.Shared.Next(100000, 999999).ToString(CultureInfo.InvariantCulture)}",
            documentNumber = request.DocumentNumber,
            issuingCountry = request.IssuingCountry,
            expectedArrival = request.ExpectedArrival,
            expectedDeparture = request.ExpectedDeparture,
            inboundFlight = request.Flight,
        }, settings, clients, json);

    private static async Task<Delivery> SendAsync(string country, string path, object item, SimulatorOptions settings, IHttpClientFactory clients, JsonSerializerOptions json)
    {
        if (!settings.TryGetIntegration(country, out var baseUrl) || !settings.WebhookSecrets.TryGetValue(country, out var secret))
        {
            return Delivery.UnknownCountry;
        }

        var body = JsonSerializer.Serialize(new { items = new[] { item } }, json);
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        var signature = Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"movement.{timestamp}.{body}")));
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(new Uri(baseUrl), path)) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        request.Headers.Add("X-Vnti-Signature", $"t={timestamp},v1={signature}");
        using var response = await clients.CreateClient("nodes").SendAsync(request);
        return new Delivery((int)response.StatusCode, await response.Content.ReadAsStringAsync());
    }
}

/// <summary>What the node answered to a signed callback or feed: its HTTP status and body (0 = no node configured for the country).</summary>
public sealed record Delivery(int Status, string Body)
{
    public static readonly Delivery UnknownCountry = new(0, string.Empty);

    public bool Accepted => Status is >= 200 and < 300;

    public IResult ToResult() => Status == 0 ? Results.NotFound() : Results.Content(Body, "application/json", statusCode: Status);
}
