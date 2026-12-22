using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Vnti.Core.Services;
using Vnti.Core.Services.Operator;
using Vnti.Core.Services.Providers;

namespace Vnti.Infra.Integration.Operator;

/// <summary>
/// ADR-073: the node's payment port when the country is in operator mode (Payments:Collection = operator). The node
/// prices and records its order as before; the checkout, refunds and the reconciliation record come from the operator
/// payment service, which collects on the operator's merchant account and forwards the provider's events back signed
/// with this country's webhook secret.
/// </summary>
public sealed class OperatorPaymentClient(HttpClient http, string country, string secret, TimeProvider timeProvider) : IPaymentProvider
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<Checkout> CreateCheckoutAsync(CheckoutRequest request, CancellationToken cancellationToken)
    {
        var lines = request.Lines ?? [new CheckoutLine("fee", request.Description, "government", null, request.Amount, null)];
        var body = new OperatorCheckoutRequest(request.OrderId, request.Amount, request.Currency, request.Description, request.ReturnUrl.ToString(), request.WebhookUrl.ToString(), lines, request.Reference);
        var answer = await SendAsync<OperatorCheckoutResponse>(HttpMethod.Post, "/operator/v1/checkouts", body, cancellationToken);
        return new Checkout(answer.CheckoutId, new Uri(answer.CheckoutUrl));
    }

    public async Task<string> RefundAsync(RefundRequest request, CancellationToken cancellationToken) =>
        (await SendAsync<OperatorRefundResponse>(HttpMethod.Post, "/operator/v1/refunds", new OperatorRefundRequest(request.CheckoutId, request.Amount, request.Currency, request.IdempotencyKey), cancellationToken)).Reference;

    public async Task<IReadOnlyList<ProviderPaymentRecord>> SettlementAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) =>
        await SendAsync<List<ProviderPaymentRecord>>(HttpMethod.Get, $"/operator/v1/payments/records?from={Uri.EscapeDataString(from.ToString("O"))}&to={Uri.EscapeDataString(to.ToString("O"))}", null, cancellationToken);

    private async Task<T> SendAsync<T>(HttpMethod method, string pathAndQuery, object? body, CancellationToken cancellationToken)
    {
        var text = body is null ? string.Empty : JsonSerializer.Serialize(body, Json);
        using var request = new HttpRequestMessage(method, pathAndQuery);
        if (body is not null)
        {
            request.Content = new StringContent(text, Encoding.UTF8, "application/json");
        }

        request.Headers.Add(OperatorWire.CountryHeader, country);
        request.Headers.Add(OperatorWire.SignatureHeader, OperatorWire.Header(secret, timeProvider.GetUtcNow(), method.Method, pathAndQuery, text));
        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, cancellationToken);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            throw new ProviderUnavailableException("payments", e);
        }

        using (response)
        {
            if ((int)response.StatusCode >= 500)
            {
                throw new ProviderUnavailableException("payments");
            }

            if (!response.IsSuccessStatusCode)
            {
                throw ServiceProblemException.Conflict("operator-refused", $"the operator payment service refused the request ({(int)response.StatusCode})");
            }

            return await response.Content.ReadFromJsonAsync<T>(Json, cancellationToken) ?? throw new ProviderUnavailableException("payments");
        }
    }
}

/// <summary>
/// ADR-073: the operator's own payment provider in the demo: the simulator's SimPay with the operator's merchant account.
/// Synthetic, not a real provider interface; a real deployment replaces it with the operator's licensed provider.
/// </summary>
public sealed class SimPayOperatorProvider(HttpClient http, string merchant) : IPaymentProvider
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<Checkout> CreateCheckoutAsync(CheckoutRequest request, CancellationToken cancellationToken)
    {
        using var response = await http.PostAsJsonAsync("payments/v1/checkouts", new
        {
            request.OrderId,
            request.Amount,
            request.Currency,
            request.Description,
            ReturnUrl = request.ReturnUrl.ToString(),
            WebhookUrl = request.WebhookUrl.ToString(),
            Merchant = merchant,
        }, Json, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new ProviderUnavailableException("payments");
        }

        var body = await response.Content.ReadFromJsonAsync<CheckoutBody>(Json, cancellationToken);
        return new Checkout(body!.CheckoutId, new Uri(body.CheckoutUrl));
    }

    public async Task<string> RefundAsync(RefundRequest request, CancellationToken cancellationToken)
    {
        using var response = await http.PostAsJsonAsync("payments/v1/refunds", new { request.CheckoutId, request.Amount, request.Currency, request.IdempotencyKey }, Json, cancellationToken);
        if ((int)response.StatusCode >= 500)
        {
            throw new ProviderUnavailableException("payments");
        }

        if (!response.IsSuccessStatusCode)
        {
            throw ServiceProblemException.Conflict("refund-refused", $"the payment provider refused the refund ({(int)response.StatusCode})");
        }

        return (await response.Content.ReadFromJsonAsync<RefundBody>(Json, cancellationToken))!.RefundId;
    }

    public async Task<IReadOnlyList<ProviderPaymentRecord>> SettlementAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        try
        {
            var path = $"payments/v1/settlements?merchant={Uri.EscapeDataString(merchant)}&from={Uri.EscapeDataString(from.ToString("O"))}&to={Uri.EscapeDataString(to.ToString("O"))}";
            return await http.GetFromJsonAsync<List<ProviderPaymentRecord>>(path, Json, cancellationToken) ?? [];
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
        {
            throw new ProviderUnavailableException("payments", e);
        }
    }

    private sealed record CheckoutBody(string CheckoutId, string CheckoutUrl);

    private sealed record RefundBody(string RefundId);
}
