using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Vnti.Simulation.Api;

/// <summary>Entry point marker for in-process tests.</summary>
public sealed class SimulatorsEntryPoint;

internal static class Services
{
    public static readonly string[] Switchable = ["kyc", "screening", "sltd", "notifications", "financial", "payments", "carrier-link", "border", "national", "identity", "card-print"];
}

/// <summary>An authorisation as the simulated national border system keeps it: the latest revision only.</summary>
/// <summary>A linked authorisation as the simulated national ETA or eVisa system holds it (ADR-033 R2).</summary>
public sealed record NationalRecord(string AuthorisationNumber, int Revision, string Status, string ProductCode, DateTimeOffset ValidFrom, DateTimeOffset ValidUntil, string DocumentType, string DocumentIssuingCountry, string DocumentNumber, string Nationality);

public sealed record NationalRevokeRequest(string? Reason, string? Status);

public sealed record BorderRecord(string AuthorisationNumber, int Revision, string Status, string ProductCode, DateTimeOffset ValidFrom, DateTimeOffset ValidUntil, int MaxStayDays, string DocumentType, string DocumentIssuingCountry, string DocumentNumber, string Nationality, bool FastTrack = false);

public sealed record KycRequest(string TravellerRef, string DocumentType, string IssuingCountry, string DocumentNumber, string GivenNames, string Surname, DateOnly DateOfBirth, string FaceToken, IReadOnlyList<KycCapture>? AdditionalCaptures = null, KycPreviousDocument? PreviousDocument = null);

public sealed record KycPreviousDocument(string DocumentType, string IssuingCountry, string DocumentNumber);

public sealed record KycCapture(string Modality, string Token);


public sealed record ScreeningRequest(string SubjectRef, string GivenNames, string Surname, DateOnly DateOfBirth, string Nationality);

public sealed record WatchlistAddition(string Surname);

public sealed record SltdRequest(string IssuingCountry, string DocumentType, string DocumentNumber);

public sealed record CheckoutRequest(Guid OrderId, decimal Amount, string Currency, string Description, string ReturnUrl, string WebhookUrl, string Merchant);

public sealed record MailRequest(string To, string Subject, string Body);

public sealed record VerifierCheckRequest(string ClientId, string DocumentNumber, string IssuingCountry);

internal static class Payments
{
    /// <summary>
    /// Where the browser goes after the checkout. A paid order names its checkout (<c>?paid=chk_...</c>), so the merchant
    /// can say the payment is being confirmed; it is only a hint, the signed webhook is what proves the payment.
    /// </summary>
    public static string ReturnAddress(CheckoutRecord checkout) => checkout.Status == "paid"
        ? Microsoft.AspNetCore.WebUtilities.QueryHelpers.AddQueryString(checkout.ReturnUrl, "paid", checkout.CheckoutId)
        : checkout.ReturnUrl;

    /// <param name="webhook">False only in tests: the provider captures but the merchant never hears of it, for reconciliation.</param>
    public static async Task<(CheckoutRecord? Checkout, int WebhookStatus)> CompleteAsync(string id, bool paid, SimulatorState state, SimulatorOptions settings, IHttpClientFactory clients, JsonSerializerOptions json, bool webhook = true)
    {
        if (!state.Checkouts.TryGetValue(id, out var checkout))
        {
            return (null, 0);
        }

        checkout.Status = paid ? "paid" : "declined";
        return (checkout, webhook ? await SendAsync(checkout, paid ? "checkout.completed" : "checkout.failed", checkout.Amount, settings, clients, json) : 0);
    }

    /// <summary>
    /// Accepts a refund and confirms it by webhook a moment later, as a real provider does; the node
    /// is still inside the request that asked for it, so an immediate webhook would wait on its lock.
    /// </summary>
    public static IResult Refund(RefundRequestBody request, SimulatorState state, SimulatorOptions settings, IHttpClientFactory clients, JsonSerializerOptions json)
    {
        if (state.IsDown("payments"))
        {
            return Results.StatusCode(503);
        }

        if (!state.Checkouts.TryGetValue(request.CheckoutId, out var checkout) || checkout.Status != "paid")
        {
            return Results.Conflict(new { error = "checkout not paid" });
        }

        if (state.Refunds.TryGetValue(request.IdempotencyKey, out var existing))
        {
            return Results.Ok(new { refundId = existing });
        }

        lock (checkout)
        {
            if (request.Amount <= 0 || checkout.Refunded + request.Amount > checkout.Amount || !string.Equals(request.Currency, checkout.Currency, StringComparison.OrdinalIgnoreCase))
            {
                return Results.Conflict(new { error = "refund exceeds the amount paid" });
            }

            checkout.Refunded += request.Amount;
        }

        var refundId = $"re_{Guid.NewGuid():N}"[..24];
        state.Refunds[request.IdempotencyKey] = refundId;
        _ = Task.Run(async () =>
        {
            await Task.Delay(TimeSpan.FromMilliseconds(300));
            await SendAsync(checkout, "refund.succeeded", request.Amount, settings, clients, json);
        });
        return Results.Ok(new { refundId });
    }

    /// <summary>Test-only: a card holder disputes the payment (opened), and the dispute ends (won or lost).</summary>
    public static async Task<IResult> DisputeAsync(string id, string outcome, SimulatorState state, SimulatorOptions settings, IHttpClientFactory clients, JsonSerializerOptions json)
    {
        if (!state.Checkouts.TryGetValue(id, out var checkout) || outcome is not ("opened" or "won" or "lost"))
        {
            return Results.NotFound();
        }

        checkout.ChargedBack = outcome == "lost";
        return Results.Ok(new { webhookStatus = await SendAsync(checkout, $"dispute.{outcome}", checkout.Amount, settings, clients, json) });
    }

    private static async Task<int> SendAsync(CheckoutRecord checkout, string type, decimal amount, SimulatorOptions settings, IHttpClientFactory clients, JsonSerializerOptions json)
    {
        var body = JsonSerializer.Serialize(new
        {
            eventId = $"evt_{Guid.NewGuid():N}",
            type,
            checkoutId = checkout.CheckoutId,
            orderId = checkout.OrderId,
            amount,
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
            return (int)response.StatusCode;
        }
        catch (HttpRequestException)
        {
            return 0;
        }
    }
}

public sealed record RefundRequestBody(string CheckoutId, decimal Amount, string Currency, string IdempotencyKey);

internal static class Verification
{
    /// <summary>
    /// The carrier's view (FR-CRE-012): ask the destination node; when it does not answer (or the
    /// "carrier-link" outage is on), read that destination's fallback from the home and return it.
    /// </summary>
    public static async Task<string> CheckAsync(SimulatorOptions settings, SimulatorState state, IHttpClientFactory clients, string clientId, string documentNumber, string issuingCountry)
    {
        var verifier = settings.Verifiers.FirstOrDefault(v => v.ClientId == clientId);
        if (verifier is null || !settings.Nodes.TryGetValue(verifier.Country, out var nodeUrl))
        {
            return """{"error":"unknown relying party"}""";
        }

        if (state.IsDown("carrier-link"))
        {
            return await FallbackAsync(settings, clients, verifier.Country);
        }

        try
        {
            return await AskNodeAsync(verifier, nodeUrl, settings.TryGetIntegration(verifier.Country, out var integrationUrl) ? integrationUrl : nodeUrl, clients, documentNumber, issuingCountry);
        }
        catch (HttpRequestException)
        {
            return await FallbackAsync(settings, clients, verifier.Country);
        }
    }

    private static async Task<string> FallbackAsync(SimulatorOptions settings, IHttpClientFactory clients, string country)
    {
        JsonElement? policy = null;
        try
        {
            var home = settings.Homes.Values.FirstOrDefault() ?? throw new HttpRequestException("no home service configured");
            var policies = await clients.CreateClient("nodes").GetFromJsonAsync<JsonElement>($"{home.TrimEnd('/')}/carrier-policies");
            policy = policies.EnumerateArray().Where(p => p.GetProperty("destination").GetString() == country).Select(p => (JsonElement?)p).FirstOrDefault();
        }
        catch (HttpRequestException)
        {
        }

        return JsonSerializer.Serialize(new { result = "unavailable", destination = country, fallback = policy });
    }

    /// <summary>Access tokens per verifier client, reused until a minute before they expire, as a real carrier system would.</summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (string Token, DateTimeOffset ExpiresAt)> Tokens = new(StringComparer.Ordinal);

    private static async Task<string> AskNodeAsync(VerifierClient verifier, string nodeUrl, string integrationUrl, IHttpClientFactory clients, string documentNumber, string issuingCountry, bool retried = false)
    {
        var http = clients.CreateClient("nodes");
        var cacheKey = $"{verifier.ClientId}|{nodeUrl}";
        string? accessToken = Tokens.TryGetValue(cacheKey, out var cached) && cached.ExpiresAt > DateTimeOffset.UtcNow.AddMinutes(1) ? cached.Token : null;
        if (accessToken is null)
        {
            var clientId = verifier.ClientId;
            using var rsa = RSA.Create();
            rsa.ImportFromPem(await File.ReadAllTextAsync(verifier.KeyPath));
            var tokenEndpoint = $"{integrationUrl.TrimEnd('/')}/verification/v1/token";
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

            using var tokenResponse = await http.PostAsync(tokenEndpoint, new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "client_credentials",
                ["client_assertion_type"] = "urn:ietf:params:oauth:client-assertion-type:jwt-bearer",
                ["client_assertion"] = assertion,
            }));
            var tokenBody = await tokenResponse.Content.ReadAsStringAsync();
            if ((int)tokenResponse.StatusCode >= 500)
            {
                throw new HttpRequestException("node unavailable");
            }

            if (!tokenResponse.IsSuccessStatusCode)
            {
                return tokenBody;
            }

            var token = JsonDocument.Parse(tokenBody).RootElement;
            accessToken = token.GetProperty("access_token").GetString()!;
            Tokens[cacheKey] = (accessToken, DateTimeOffset.UtcNow.AddSeconds(token.GetProperty("expires_in").GetInt32()));
        }

        using var check = new HttpRequestMessage(HttpMethod.Post, $"{nodeUrl.TrimEnd('/')}/api/countries/{verifier.Country}/verification/check")
        {
            Content = JsonContent.Create(new { documentNumber, issuingCountry }),
        };
        check.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);
        using var checkResponse = await http.SendAsync(check);
        if (checkResponse.StatusCode == System.Net.HttpStatusCode.Unauthorized && !retried)
        {
            // The cached token is no longer accepted (node restarted with new keys, or revoked): get a new one once.
            Tokens.TryRemove(cacheKey, out _);
            return await AskNodeAsync(verifier, nodeUrl, integrationUrl, clients, documentNumber, issuingCountry, retried: true);
        }

        if ((int)checkResponse.StatusCode >= 500)
        {
            throw new HttpRequestException("node unavailable");
        }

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
          .result { border: 2px solid; border-radius: .5rem; padding: .75rem 1rem; margin: 1rem 0; font-size: 1.05rem; font-weight: 600; }
          .result.ok { background: #ecfdf5; border-color: #047857; color: #065f46; } .result.bad { background: #fef2f2; border-color: #b91c1c; color: #7f1d1d; }
          table { border-collapse: collapse; width: 100%; font-size: .9rem; } td, th { border-bottom: 1px solid #e5e7eb; padding: .4rem; text-align: left; vertical-align: top; }
          label { display: block; margin: .6rem 0; } input, select { display: block; padding: .4rem; min-width: 18rem; }
          button { padding: .5rem 1rem; margin-right: .5rem; border-radius: .4rem; border: 1px solid #111827; background: #111827; color: white; cursor: pointer; }
          button.secondary { background: white; color: #111827; } .amount { font-size: 2rem; font-weight: 600; } .note { color: #6b7280; font-size: .85rem; }
        </style></head>
        <body><div class="banner">SIMULATOR: synthetic data only. Not a real provider.</div><h1>{{WebUtility.HtmlEncode(title)}}</h1>{{body}}</body></html>
        """;
}
