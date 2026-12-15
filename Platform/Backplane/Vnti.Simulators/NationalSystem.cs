using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Vnti.Simulators;

/// <summary>The simulated national ETA or eVisa system's side of the link (ADR-033 R2). Synthetic only.</summary>
public static class NationalSystem
{
    public static string Reference(string country, string number) => $"NAT-{country.ToUpperInvariant()}-{number}";

    /// <summary>Revokes (or suspends) a national record and tells the destination's node with a signed callback.</summary>
    public static async Task<IResult> RevokeAsync(string country, string number, NationalRevokeRequest request, SimulatorOptions settings, IHttpClientFactory clients, JsonSerializerOptions json)
    {
        var code = country.ToUpperInvariant();
        if (!settings.Nodes.TryGetValue(code, out var baseUrl) || !settings.WebhookSecrets.TryGetValue(code, out var secret))
        {
            return Results.NotFound();
        }

        var body = JsonSerializer.Serialize(new { reference = Reference(code, number), status = request.Status ?? "revoked", reason = request.Reason }, json);
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        var signature = Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"national.{timestamp}.{body}")));
        using var message = new HttpRequestMessage(HttpMethod.Post, new Uri(new Uri(baseUrl), "national/v1/revocations")) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        message.Headers.Add("X-Vnti-Signature", $"t={timestamp},v1={signature}");
        using var response = await clients.CreateClient("nodes").SendAsync(message);
        var text = await response.Content.ReadAsStringAsync();
        return Results.Content(text, "application/json", statusCode: (int)response.StatusCode);
    }
}
