using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Vnti.Simulation.Api;

/// <summary>What the node sends to open a destination identity session (ADR-034).</summary>
public sealed record IdentitySessionStart(string Reference, string DocumentType, string IssuingCountry, string DocumentNumber, string GivenNames, string Surname, DateOnly DateOfBirth, string Nationality, string? ResultUrl);

public sealed record IdentitySessionRecord(string SessionId, string Country, IdentitySessionStart Request, DateTimeOffset OpenedAt)
{
    public string Status { get; set; } = "open";
}

/// <summary>
/// A simulated destination identity provider (ADR-034): the traveller opens the session page, "reads the chip" and "takes
/// a selfie", and the provider posts the outcomes to the destination's node, signed. Synthetic only; no image is taken.
/// </summary>
public static class IdentitySessions
{
    public static readonly ConcurrentDictionary<string, IdentitySessionRecord> Sessions = new(StringComparer.Ordinal);

    public static IResult Start(string country, IdentitySessionStart request, SimulatorState state, SimulatorOptions settings)
    {
        if (state.IsDown("identity"))
        {
            return Results.StatusCode(503);
        }

        var id = "ids_" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(8));
        Sessions[id] = new IdentitySessionRecord(id, country.ToUpperInvariant(), request, DateTimeOffset.UtcNow);
        return Results.Ok(new { sessionId = id, sessionUrl = $"{settings.PublicBaseUrl.TrimEnd('/')}/identity/{id}" });
    }

    public static IResult Page(string id) => !Sessions.TryGetValue(id, out var session)
        ? Results.NotFound()
        : Results.Content(Html.Page($"Identity verification for {session.Country}", $"""
            <p>Destination <strong>{WebUtility.HtmlEncode(session.Country)}</strong> verifies the holder of passport {WebUtility.HtmlEncode(session.Request.IssuingCountry)} {WebUtility.HtmlEncode(Mask(session.Request.DocumentNumber))}.</p>
            <p>A real provider would read the passport chip by NFC and take a selfie with liveness detection here, then match the selfie to the chip photo.</p>
            <p>Status: {WebUtility.HtmlEncode(session.Status)}</p>
            <form method="post" action="/identity/{id}">
              <button name="outcome" value="passed">Complete (all checks pass)</button>
              <button name="outcome" value="review" class="secondary">Complete (low face match)</button>
              <button name="outcome" value="failed" class="secondary">Complete (liveness fails)</button>
            </form>
            <p class="note">Synthetic: no image or chip data is collected.</p>
            """), "text/html");

    public static async Task<(IdentitySessionRecord? Session, int CallbackStatus)> CompleteAsync(string id, string outcome, SimulatorOptions settings, IHttpClientFactory clients, JsonSerializerOptions json)
    {
        if (!Sessions.TryGetValue(id, out var session) || session.Status != "open")
        {
            return (null, 0);
        }

        if (!settings.Nodes.TryGetValue(session.Country, out var baseUrl) || !settings.WebhookSecrets.TryGetValue(session.Country, out var secret))
        {
            return (session, 0);
        }

        session.Status = outcome;
        object[] checks = outcome switch
        {
            "failed" => [Check("ChipPassiveAuthentication", "passed", 1m), Check("Liveness", "failed", 0.12m), Check("FaceMatch", "notchecked", null)],
            "review" => [Check("ChipPassiveAuthentication", "passed", 1m), Check("Liveness", "passed", 0.97m), Check("FaceMatch", "inconclusive", 0.82m)],
            _ => [Check("ChipPassiveAuthentication", "passed", 1m), Check("Liveness", "passed", 0.98m), Check("FaceMatch", "passed", 0.97m)],
        };
        var body = JsonSerializer.Serialize(new { reference = session.Request.Reference, sessionId = id, checks }, json);
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        var signature = Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"identity.{timestamp}.{body}")));
        using var message = new HttpRequestMessage(HttpMethod.Post, new Uri(new Uri(baseUrl), "identity/v1/sessions/result")) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        message.Headers.Add("X-Vnti-Signature", $"t={timestamp},v1={signature}");
        using var response = await clients.CreateClient("nodes").SendAsync(message);
        return (session, (int)response.StatusCode);
    }

    private static object Check(string kind, string outcome, decimal? confidence) => new { kind, outcome, confidence };

    private static string Mask(string number) => number.Length <= 3 ? "***" : new string('*', number.Length - 3) + number[^3..];
}
