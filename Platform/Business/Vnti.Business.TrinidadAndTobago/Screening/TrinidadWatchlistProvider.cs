using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Assessments;
using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Providers;

namespace Vnti.Business.TrinidadAndTobago.Screening;

// SYNTHETIC CONTRACT. This is not the interface of any real Trinidadian system: it was made up to show how a country adapter
// maps a national system's own request and answer to the VNTI screening port. Replace these records and the mapping when
// Trinidad and Tobago supplies the real specification. See docs/development/country-adapter-sample.md.

internal sealed record WatchlistSearch(
    [property: JsonPropertyName("transactionId")] string TransactionId,
    [property: JsonPropertyName("subject")] SearchSubject Subject);

internal sealed record SearchSubject(
    [property: JsonPropertyName("name")] SubjectName Name,
    [property: JsonPropertyName("dob")] string Dob,
    [property: JsonPropertyName("citizenship")] string Citizenship);

internal sealed record SubjectName([property: JsonPropertyName("first")] string First, [property: JsonPropertyName("last")] string Last);

internal sealed record SearchAnswer(
    [property: JsonPropertyName("transactionId")] string? TransactionId,
    [property: JsonPropertyName("searchedLists")] IReadOnlyList<SearchedList>? SearchedLists,
    [property: JsonPropertyName("results")] IReadOnlyList<SearchResult>? Results);

internal sealed record SearchedList([property: JsonPropertyName("listId")] string ListId, [property: JsonPropertyName("listDate")] string? ListDate, [property: JsonPropertyName("searched")] bool Searched);

internal sealed record SearchResult([property: JsonPropertyName("listId")] string ListId, [property: JsonPropertyName("matchCategory")] string MatchCategory, [property: JsonPropertyName("percent")] int Percent);

/// <summary>Credentials of Trinidad and Tobago's watchlist service: Business:Screening:ClientId and Business:Screening:ClientSecret.</summary>
public sealed record TrinidadWatchlistCredentials(string? ClientId, string? ClientSecret)
{
    public bool Complete => !string.IsNullOrWhiteSpace(ClientId) && !string.IsNullOrWhiteSpace(ClientSecret);
}

/// <summary>
/// WORKED SAMPLE (synthetic contract): Trinidad and Tobago's watchlist service behind the VNTI screening port. Differs from
/// Jordan's and Jamaica's on purpose: a client id and secret pair, yyyyMMdd dates, a searched flag per list, and EXACT or
/// PARTIAL results with a percentage. Fail-safe rules as in the other samples.
/// </summary>
public sealed class TrinidadWatchlistProvider(HttpClient http, TrinidadWatchlistCredentials credentials, ILogger<TrinidadWatchlistProvider> logger) : IScreeningProvider
{
    public const string Name = "tt-watchlist";
    public const string Path = "tto/watchlist/api/search";

    /// <summary>The lists the service must report as searched; a missing one makes the check Unavailable.</summary>
    public static readonly IReadOnlyList<string> RequiredLists = ["UNSC", "TTPS-WL"];

    public static string SourceOf(string list) => $"{Name}/{list.ToUpperInvariant()}";

    public async Task<ScreeningOutcome> ScreenAsync(ScreeningRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!credentials.Complete)
        {
            logger.LogError("Trinidad and Tobago watchlist: Business:Screening:ClientId or ClientSecret is not set; screening is reported unavailable");
            return Unavailable(null);
        }

        try
        {
            var search = new WatchlistSearch(request.SubjectRef, new SearchSubject(new SubjectName(request.GivenNames, request.Surname), request.DateOfBirth.ToString("yyyyMMdd", CultureInfo.InvariantCulture), request.Nationality));
            using var message = new HttpRequestMessage(HttpMethod.Post, Path) { Content = JsonContent.Create(search) };
            message.Headers.Add("X-Client-Id", credentials.ClientId);
            message.Headers.Add("X-Client-Secret", credentials.ClientSecret);
            using var response = await http.SendAsync(message, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var status = (int)response.StatusCode;
                if (response.StatusCode is HttpStatusCode.TooManyRequests || status >= 500)
                {
                    logger.LogWarning("Trinidad and Tobago watchlist answered {Status} for transaction {TransactionId}", status, request.SubjectRef);
                }
                else
                {
                    logger.LogError("Trinidad and Tobago watchlist answered {Status} for transaction {TransactionId}", status, request.SubjectRef);
                }
                return Unavailable(null);
            }

            var answer = await response.Content.ReadFromJsonAsync<SearchAnswer>(cancellationToken);
            if (answer is null || !string.Equals(answer.TransactionId, request.SubjectRef, StringComparison.Ordinal))
            {
                logger.LogError("Trinidad and Tobago watchlist: the answer does not belong to transaction {TransactionId}", request.SubjectRef);
                return Unavailable(null);
            }

            var reported = (answer.SearchedLists ?? []).GroupBy(l => l.ListId.ToUpperInvariant()).ToDictionary(g => g.Key, g => g.First());
            var sources = RequiredLists
                .Select(id => reported.TryGetValue(id, out var list)
                    ? new ScreeningSourceStatus(SourceOf(id), ScreeningSourceKind.Official, list.ListDate, list.Searched && list.ListDate is { Length: > 0 })
                    : new ScreeningSourceStatus(SourceOf(id), ScreeningSourceKind.Official, null, false))
                .ToList();
            var hits = (answer.Results ?? [])
                .Select(r => new ScreeningHitData(
                    SourceOf(r.ListId), ScreeningSourceKind.Official,
                    reported.TryGetValue(r.ListId.ToUpperInvariant(), out var l) ? l.ListDate ?? string.Empty : string.Empty,
                    string.Equals(r.MatchCategory, "EXACT", StringComparison.OrdinalIgnoreCase) ? ScreeningAggregation.HitMatch : ScreeningAggregation.HitPossibleMatch,
                    Math.Clamp(r.Percent, 0, 100) / 100m,
                    $"list={r.ListId.ToUpperInvariant()}; category={r.MatchCategory.ToUpperInvariant()}"))
                .ToList();
            return new ScreeningOutcome(ScreeningAggregation.Combine(sources, hits, answer.TransactionId), sources, hits);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or NotSupportedException)
        {
            logger.LogWarning("Trinidad and Tobago watchlist: no usable answer for transaction {TransactionId} ({Error})", request.SubjectRef, e.GetType().Name);
            return Unavailable(null);
        }
    }

    private static ScreeningOutcome Unavailable(string? reference) =>
        new(new CheckResult(CheckKinds.Screening, CheckStatus.Unavailable, CheckResultCodes.Unavailable, reference), [], []);
}
