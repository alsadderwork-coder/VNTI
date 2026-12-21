using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Assessments;
using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Providers;

namespace Vnti.Business.Jordan.Screening;

/// <summary>Settings of Jordan's watchlist adapter: the "Business:Screening" section of the JO Business host.</summary>
public sealed record JordanWatchlistOptions(string? ApiKey, IReadOnlyList<string> Lists)
{
    /// <summary>The lists asked for when Business:Screening:Lists is not set.</summary>
    public static readonly IReadOnlyList<string> DefaultLists = ["UN", "NATIONAL"];

    public static JordanWatchlistOptions From(string? apiKey, string? lists) =>
        new(
            string.IsNullOrWhiteSpace(apiKey) ? null : apiKey.Trim(),
            string.IsNullOrWhiteSpace(lists)
                ? DefaultLists
                : lists.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(l => l.ToUpperInvariant()).Distinct().ToList());
}

/// <summary>
/// WORKED SAMPLE of a country adapter (synthetic contract, see JordanWatchlistContract.cs). It binds the VNTI screening port
/// (<see cref="IScreeningProvider"/>, used by the built-in Screening activity) to Jordan's own watchlist service, and shows
/// the four things every real adapter has to do:
/// <list type="number">
/// <item>Map the VNTI request to the national system's request (field names, date format, which lists to search).</item>
/// <item>Authenticate with a credential from the secret store (Business:Screening:ApiKey), never from the repository.</item>
/// <item>Map the answer back: each list becomes a source with its edition (FR-SEC-004), HIT a match, REVIEW a possible match.</item>
/// <item>Fail safe: any error, timeout, unexpected answer or list not searched makes the check Unavailable, never Clear
/// (FR-SEC-008), and nothing personal is written to the log.</item>
/// </list>
/// </summary>
public sealed class JordanWatchlistScreeningProvider(HttpClient http, JordanWatchlistOptions options, ILogger<JordanWatchlistScreeningProvider> logger) : IScreeningProvider
{
    public const string Name = "jo-watchlist";
    public const string ApiKeyHeader = "X-Api-Key";
    public const string InquiryPath = "jor/watchlist/v2/inquiries";
    public const string DecisionHit = "HIT";
    public const string DecisionReview = "REVIEW";
    public const string ListOk = "OK";

    /// <summary>The VNTI source name of one of the service's lists, for example "jo-watchlist/UN".</summary>
    public static string SourceOf(string list) => $"{Name}/{list.ToUpperInvariant()}";

    public async Task<ScreeningOutcome> ScreenAsync(ScreeningRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (options.ApiKey is null)
        {
            logger.LogError("Jordan watchlist: Business:Screening:ApiKey is not set; screening is reported unavailable");
            return Unavailable(null);
        }

        // 1. The national system's own request.
        var inquiry = new WatchlistInquiry(
            request.SubjectRef,
            new WatchlistPerson(request.GivenNames, request.Surname, request.DateOfBirth.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), request.Nationality),
            options.Lists);

        try
        {
            using var message = new HttpRequestMessage(HttpMethod.Post, InquiryPath) { Content = JsonContent.Create(inquiry) };
            // 2. The credential travels in a header; the value comes from configuration (the Business Secret in Kubernetes).
            message.Headers.Add(ApiKeyHeader, options.ApiKey);
            using var response = await http.SendAsync(message, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                LogRefusal(response.StatusCode, request.SubjectRef);
                return Unavailable(null);
            }

            var answer = await response.Content.ReadFromJsonAsync<WatchlistAnswer>(cancellationToken);
            if (answer is null || !string.Equals(answer.InquiryRef, request.SubjectRef, StringComparison.Ordinal))
            {
                // An answer for another inquiry is never used.
                logger.LogError("Jordan watchlist: the answer does not belong to inquiry {InquiryRef}", request.SubjectRef);
                return Unavailable(answer?.ServiceRef);
            }

            return Map(answer);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or NotSupportedException)
        {
            logger.LogWarning("Jordan watchlist: no usable answer for inquiry {InquiryRef} ({Error})", request.SubjectRef, e.GetType().Name);
            return Unavailable(null);
        }
    }

    /// <summary>3. The answer in VNTI terms. A list that was asked for but not reported counts as not searched.</summary>
    private ScreeningOutcome Map(WatchlistAnswer answer)
    {
        var reported = (answer.Lists ?? []).GroupBy(l => l.Code.ToUpperInvariant()).ToDictionary(g => g.Key, g => g.First());
        var sources = options.Lists
            .Select(code => reported.TryGetValue(code, out var list)
                ? new ScreeningSourceStatus(SourceOf(code), ScreeningSourceKind.Official, list.Edition, string.Equals(list.Status, ListOk, StringComparison.OrdinalIgnoreCase) && list.Edition is { Length: > 0 })
                : new ScreeningSourceStatus(SourceOf(code), ScreeningSourceKind.Official, null, false))
            .ToList();

        var hits = new List<ScreeningHitData>();
        foreach (var candidate in answer.Candidates ?? [])
        {
            var code = candidate.List.ToUpperInvariant();
            var edition = reported.TryGetValue(code, out var list) ? list.Edition ?? string.Empty : string.Empty;
            // Only the service's HIT is a match; anything else it returns goes to an officer as a possible match, never dropped.
            var matchType = string.Equals(candidate.Decision, DecisionHit, StringComparison.OrdinalIgnoreCase) ? ScreeningAggregation.HitMatch : ScreeningAggregation.HitPossibleMatch;
            var matchedOn = candidate.MatchedOn is { Count: > 0 } fields ? string.Join(",", fields.Select(f => f.ToLowerInvariant()).Order(StringComparer.Ordinal)) : "unspecified";
            hits.Add(new ScreeningHitData(SourceOf(code), ScreeningSourceKind.Official, edition, matchType, Math.Clamp(candidate.Score, 0, 100) / 100m, $"list={code}; matched_on={matchedOn}"));
        }

        var reference = answer.ServiceRef ?? answer.InquiryRef;
        return new ScreeningOutcome(ScreeningAggregation.Combine(sources, hits, reference), sources, hits);
    }

    private void LogRefusal(HttpStatusCode status, string inquiryRef)
    {
        if (status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            logger.LogError("Jordan watchlist refused the credential ({Status}) for inquiry {InquiryRef}: check Business:Screening:ApiKey", (int)status, inquiryRef);
        }
        else if (status is HttpStatusCode.TooManyRequests || (int)status >= 500)
        {
            logger.LogWarning("Jordan watchlist is unavailable ({Status}) for inquiry {InquiryRef}", (int)status, inquiryRef);
        }
        else
        {
            logger.LogError("Jordan watchlist rejected inquiry {InquiryRef} ({Status}): the request mapping may be out of date", inquiryRef, (int)status);
        }
    }

    private static ScreeningOutcome Unavailable(string? reference) =>
        new(new CheckResult(CheckKinds.Screening, CheckStatus.Unavailable, CheckResultCodes.Unavailable, reference), [], []);
}
