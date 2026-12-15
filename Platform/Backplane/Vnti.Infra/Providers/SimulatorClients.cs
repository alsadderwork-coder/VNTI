using System.Net.Http.Json;
using System.Text.Json;
using Vnti.Core.Domain.Assessments;
using Vnti.Core.Services.Assessments;
using Vnti.Core.Services.Financial;
using Vnti.Core.Services.Providers;

namespace Vnti.Infra.Providers;

// HTTP bindings of the provider ports to the VNTI simulators (synthetic data only, CLAUDE.md
// section 4). A production deployment replaces these bindings, not the ports.

public sealed class SimulatorScreeningProvider(HttpClient http) : IScreeningProvider
{
    public const string Name = "simulator-screening";

    public async Task<ScreeningOutcome> ScreenAsync(ScreeningRequest request, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await http.PostAsJsonAsync("screening/v1/checks", request, SimulatorJson.Options, cancellationToken);
            response.EnsureSuccessStatusCode();
            var body = await response.Content.ReadFromJsonAsync<SimulatorScreeningResponse>(SimulatorJson.Options, cancellationToken)
                ?? throw new JsonException("empty screening response");
            var sources = body.Sources.Select(s => new ScreeningSourceStatus(s.Source, s.Kind, s.ListVersion, s.Available)).ToList();
            var hits = body.Hits.Select(h => new ScreeningHitData(h.Source, h.SourceKind, h.ListVersion, h.MatchType, h.Confidence, h.MatchAttributes)).ToList();
            return new ScreeningOutcome(ScreeningAggregation.Combine(sources, hits, body.Reference), sources, hits);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
        {
            return new ScreeningOutcome(new CheckResult(CheckKindNames.Screening, CheckStatus.Unavailable, CheckResultCodes.Unavailable, null), [], []);
        }
    }

    private sealed record SourceDto(string Source, ScreeningSourceKind Kind, string? ListVersion, bool Available);

    private sealed record HitDto(string Source, ScreeningSourceKind SourceKind, string ListVersion, string MatchType, decimal Confidence, string MatchAttributes);

    private sealed record SimulatorScreeningResponse(string Reference, IReadOnlyList<SourceDto> Sources, IReadOnlyList<HitDto> Hits);
}

public sealed class SimulatorSltdProvider(HttpClient http) : ISltdProvider
{
    public const string Name = "simulator-sltd";

    public async Task<CheckResult> CheckAsync(DocumentCheckRequest request, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await http.PostAsJsonAsync("sltd/v1/checks", request, SimulatorJson.Options, cancellationToken);
            response.EnsureSuccessStatusCode();
            var body = await response.Content.ReadFromJsonAsync<SimulatorCheckResponse>(SimulatorJson.Options, cancellationToken);
            return new CheckResult(CheckKindNames.Sltd, CheckStatus.Completed, body!.Result, body.Reference);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
        {
            return new CheckResult(CheckKindNames.Sltd, CheckStatus.Unavailable, CheckResultCodes.Unavailable, null);
        }
    }
}

public sealed class SimulatorPaymentProvider(HttpClient http, string merchantId) : IPaymentProvider
{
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
            Merchant = merchantId,
        }, SimulatorJson.Options, cancellationToken);
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<CheckoutResponse>(SimulatorJson.Options, cancellationToken);
        return new Checkout(body!.CheckoutId, new Uri(body.CheckoutUrl));
    }

    public async Task<string> RefundAsync(RefundRequest request, CancellationToken cancellationToken)
    {
        using var response = await http.PostAsJsonAsync("payments/v1/refunds", new { request.CheckoutId, request.Amount, request.Currency, request.IdempotencyKey }, SimulatorJson.Options, cancellationToken);
        if ((int)response.StatusCode >= 500)
        {
            throw new ProviderUnavailableException("payments");
        }

        if (!response.IsSuccessStatusCode)
        {
            throw Core.Services.ServiceProblemException.Conflict("refund-refused", $"the payment provider refused the refund ({(int)response.StatusCode})");
        }

        var body = await response.Content.ReadFromJsonAsync<RefundResponse>(SimulatorJson.Options, cancellationToken);
        return body!.RefundId;
    }

    public async Task<IReadOnlyList<ProviderPaymentRecord>> SettlementAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        try
        {
            var path = $"payments/v1/settlements?merchant={Uri.EscapeDataString(merchantId)}&from={Uri.EscapeDataString(from.ToString("O"))}&to={Uri.EscapeDataString(to.ToString("O"))}";
            return await http.GetFromJsonAsync<List<ProviderPaymentRecord>>(path, SimulatorJson.Options, cancellationToken) ?? [];
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
        {
            throw new ProviderUnavailableException("payments", e);
        }
    }

    private sealed record CheckoutResponse(string CheckoutId, string CheckoutUrl);

    private sealed record RefundResponse(string RefundId);
}

public sealed class SimulatorIdentityVerificationProvider(HttpClient http) : IIdentityVerificationProvider
{
    public async Task<IdentityVerificationResult> VerifyAsync(string providerId, IdentityVerificationRequest request, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await http.PostAsJsonAsync($"kyc/v1/verifications?provider={Uri.EscapeDataString(providerId)}", request, SimulatorJson.Options, cancellationToken);
            response.EnsureSuccessStatusCode();
            var result = await response.Content.ReadFromJsonAsync<IdentityVerificationResult>(SimulatorJson.Options, cancellationToken);
            return result is { Evidence.Count: > 0 } ? result : throw new ProviderUnavailableException(providerId);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
        {
            throw new ProviderUnavailableException(providerId, e);
        }
    }
}

public sealed class SimulatorFinancialEvidenceProvider(HttpClient http) : IFinancialEvidenceProvider
{
    public const string Name = "simulator-financial";

    public Task<FinancialExtraction> AnalyseDocumentAsync(string travellerRef, string fileName, string mediaType, byte[] content, CancellationToken cancellationToken) =>
        PostAsync("financial/v1/documents", new { travellerRef, fileName, mediaType, content = Convert.ToBase64String(content) }, cancellationToken);

    public Task<FinancialExtraction> ReadOpenBankingAsync(string travellerRef, string bankId, string consentReference, CancellationToken cancellationToken) =>
        PostAsync("financial/v1/open-banking", new { travellerRef, bankId, consentReference }, cancellationToken);

    private async Task<FinancialExtraction> PostAsync(string path, object body, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await http.PostAsJsonAsync(path, body, SimulatorJson.Options, cancellationToken);
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadFromJsonAsync<FinancialExtraction>(SimulatorJson.Options, cancellationToken) ?? throw new ProviderUnavailableException(Name);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
        {
            throw new ProviderUnavailableException(Name, e);
        }
    }
}

public sealed class SimulatorDeduplicationProvider(HttpClient http) : IDeduplicationProvider
{
    public async Task<IReadOnlyList<DuplicateCandidate>> SearchAndEnrolAsync(Guid travellerId, string faceToken, CancellationToken cancellationToken)
    {
        using var response = await http.PostAsJsonAsync("dedup/v1/search-and-enrol", new { travellerId, faceToken }, SimulatorJson.Options, cancellationToken);
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<DedupResponse>(SimulatorJson.Options, cancellationToken);
        return body!.Candidates;
    }

    public async Task<decimal?> VerifyEnrolledAsync(Guid travellerId, string faceToken, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await http.PostAsJsonAsync("dedup/v1/verify", new { travellerId, faceToken }, SimulatorJson.Options, cancellationToken);
            response.EnsureSuccessStatusCode();
            return (await response.Content.ReadFromJsonAsync<VerifyResponse>(SimulatorJson.Options, cancellationToken))!.Score;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            throw new ProviderUnavailableException("dedup", e);
        }
    }

    private sealed record DedupResponse(IReadOnlyList<DuplicateCandidate> Candidates);

    private sealed record VerifyResponse(decimal? Score);
}

public sealed class SimulatorNotificationProvider(HttpClient http) : INotificationProvider
{
    public async Task SendAsync(string to, string subject, string body, CancellationToken cancellationToken)
    {
        using var response = await http.PostAsJsonAsync("notifications/v1/messages", new { to, subject, body }, SimulatorJson.Options, cancellationToken);
        response.EnsureSuccessStatusCode();
    }
}

internal sealed record SimulatorCheckResponse(string Reference, string Result);

internal static class SimulatorJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };
}

internal static class CheckKindNames
{
    public const string Screening = Core.Services.Catalogue.CheckKinds.Screening;
    public const string Sltd = Core.Services.Catalogue.CheckKinds.Sltd;
}

public sealed class SimulatorBorderSystemProvider(HttpClient http) : IBorderSystemProvider
{
    public async Task<string> PublishAsync(BorderAuthorisationRecord record, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await http.PutAsJsonAsync($"border/v1/authorisations/{Uri.EscapeDataString(record.AuthorisationNumber)}", record, SimulatorJson.Options, cancellationToken);
            response.EnsureSuccessStatusCode();
            var body = await response.Content.ReadFromJsonAsync<BorderAck>(SimulatorJson.Options, cancellationToken);
            return body?.Reference ?? throw new JsonException("empty border acknowledgement");
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
        {
            throw new ProviderUnavailableException(AdapterRegistry.BorderSystem, e);
        }
    }

    private sealed record BorderAck(string Reference, int Revision);
}
