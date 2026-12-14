using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Vnti.Simulators;

/// <summary>Entry point marker for in-process tests.</summary>
public sealed class SimulatorsEntryPoint;

internal static class Services
{
    public static readonly string[] Switchable = ["kyc", "dedup", "screening", "sltd", "notifications", "financial"];
}

public sealed record KycRequest(string TravellerRef, string DocumentType, string IssuingCountry, string DocumentNumber, string GivenNames, string Surname, DateOnly DateOfBirth, string FaceToken);

public sealed record DedupRequest(Guid TravellerId, string FaceToken);

public sealed record ScreeningRequest(string SubjectRef, string GivenNames, string Surname, DateOnly DateOfBirth, string Nationality);

public sealed record WatchlistAddition(string Surname);

public sealed record SltdRequest(string IssuingCountry, string DocumentType, string DocumentNumber);

public sealed record CheckoutRequest(Guid OrderId, decimal Amount, string Currency, string Description, string ReturnUrl, string WebhookUrl, string Merchant);

public sealed record MailRequest(string To, string Subject, string Body);

public sealed record VerifierCheckRequest(string ClientId, string DocumentNumber, string IssuingCountry);

internal static class Payments
{
    public static async Task<(CheckoutRecord? Checkout, int WebhookStatus)> CompleteAsync(string id, bool paid, SimulatorState state, SimulatorOptions settings, IHttpClientFactory clients, JsonSerializerOptions json)
    {
        if (!state.Checkouts.TryGetValue(id, out var checkout))
        {
            return (null, 0);
        }

        checkout.Status = paid ? "paid" : "declined";
        var body = JsonSerializer.Serialize(new
        {
            eventId = $"evt_{Guid.NewGuid():N}",
            type = paid ? "checkout.completed" : "checkout.failed",
            checkoutId = checkout.CheckoutId,
            orderId = checkout.OrderId,
            amount = checkout.Amount,
            currency = checkout.Currency,
        }, json);
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        var secret = settings.WebhookSecrets.GetValueOrDefault(checkout.Merchant) ?? string.Empty;
        var signature = Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"{timestamp}.{body}")));
        using var request = new HttpRequestMessage(HttpMethod.Post, checkout.WebhookUrl) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        request.Headers.Add("X-Vnti-Signature", $"t={timestamp},v1={signature}");
        try
        {
            using var response = await clients.CreateClient("webhooks").SendAsync(request);
            return (checkout, (int)response.StatusCode);
        }
        catch (HttpRequestException)
        {
            return (checkout, 0);
        }
    }
}

internal static class Verification
{
    public static async Task<string> CheckAsync(SimulatorOptions settings, IHttpClientFactory clients, string clientId, string documentNumber, string issuingCountry)
    {
        var verifier = settings.Verifiers.FirstOrDefault(v => v.ClientId == clientId);
        if (verifier is null || !settings.Nodes.TryGetValue(verifier.Country, out var nodeUrl))
        {
            return """{"error":"unknown relying party"}""";
        }

        using var rsa = RSA.Create();
        rsa.ImportFromPem(await File.ReadAllTextAsync(verifier.KeyPath));
        var tokenEndpoint = $"{nodeUrl.TrimEnd('/')}/verification/v1/token";
        var now = DateTime.UtcNow;
        var assertion = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = clientId,
            Audience = tokenEndpoint,
            IssuedAt = now,
            NotBefore = now,
            Expires = now.AddMinutes(2),
            Claims = new Dictionary<string, object> { ["sub"] = clientId, ["jti"] = Guid.NewGuid().ToString("N") },
            SigningCredentials = new SigningCredentials(new RsaSecurityKey(rsa.ExportParameters(true)), SecurityAlgorithms.RsaSha256),
        });

        var http = clients.CreateClient("nodes");
        using var tokenResponse = await http.PostAsync(tokenEndpoint, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "client_credentials",
            ["client_assertion_type"] = "urn:ietf:params:oauth:client-assertion-type:jwt-bearer",
            ["client_assertion"] = assertion,
        }));
        var tokenBody = await tokenResponse.Content.ReadAsStringAsync();
        if (!tokenResponse.IsSuccessStatusCode)
        {
            return tokenBody;
        }

        var accessToken = JsonDocument.Parse(tokenBody).RootElement.GetProperty("access_token").GetString();
        using var check = new HttpRequestMessage(HttpMethod.Post, $"{nodeUrl.TrimEnd('/')}/api/countries/{verifier.Country}/verification/check")
        {
            Content = JsonContent.Create(new { documentNumber, issuingCountry }),
        };
        check.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);
        using var checkResponse = await http.SendAsync(check);
        return await checkResponse.Content.ReadAsStringAsync();
    }
}

internal static class Html
{
    public static string Page(string title, string body) => $$"""
        <!doctype html>
        <html lang="en"><head><meta charset="utf-8"><title>{{WebUtility.HtmlEncode(title)}}</title>
        <style>
          body { font-family: system-ui, sans-serif; margin: 2rem auto; max-width: 960px; color: #1f2937; }
          .banner { background: #fef3c7; border: 1px solid #f59e0b; padding: .5rem 1rem; border-radius: .5rem; margin-bottom: 1.5rem; }
          table { border-collapse: collapse; width: 100%; font-size: .9rem; } td, th { border-bottom: 1px solid #e5e7eb; padding: .4rem; text-align: left; vertical-align: top; }
          label { display: block; margin: .6rem 0; } input, select { display: block; padding: .4rem; min-width: 18rem; }
          button { padding: .5rem 1rem; margin-right: .5rem; border-radius: .4rem; border: 1px solid #111827; background: #111827; color: white; cursor: pointer; }
          button.secondary { background: white; color: #111827; } .amount { font-size: 2rem; font-weight: 600; } .note { color: #6b7280; font-size: .85rem; }
        </style></head>
        <body><div class="banner">SIMULATOR: synthetic data only. Not a real provider.</div><h1>{{WebUtility.HtmlEncode(title)}}</h1>{{body}}</body></html>
        """;
}
