using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Assessments;
using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Providers;

namespace Vnti.Business.Jamaica.Screening;

// SYNTHETIC CONTRACT. This is not the interface of any real Jamaican system: it was made up to show how a country adapter
// maps a national system's own request and answer to the VNTI screening port. Replace these records and the mapping when
// Jamaica supplies the real specification; nothing outside this project changes. See docs/development/country-adapter-sample.md.

internal sealed record PersonCheck(string RequestId, string GivenNames, string Surname, DateOnly DateOfBirth, string Nationality);

internal sealed record PersonCheckResult(string? RequestId, string? CaseNumber, string? Outcome, IReadOnlyList<CheckSource>? Sources, IReadOnlyList<CheckMatch>? Matches);

internal sealed record CheckSource(string Name, string? Version, bool Reachable);

internal sealed record CheckMatch(string Source, string Strength, decimal Similarity, IReadOnlyList<string>? Fields);

/// <summary>
/// WORKED SAMPLE (synthetic contract): Jamaica's screening service behind the VNTI screening port. Differs from Jordan's on
/// purpose: a bearer token (Business:Screening:Token), ISO dates, one overall outcome plus per-source reachability, and
/// STRONG or WEAK matches with a similarity between 0 and 1. The same fail-safe rules hold: anything unexpected is
/// Unavailable, never Clear, and nothing personal is logged.
/// </summary>
public sealed class JamaicaScreeningProvider(HttpClient http, string? token, ILogger<JamaicaScreeningProvider> logger) : IScreeningProvider
{
    public const string Name = "jm-screening";
    public const string Path = "jam/screening/v1/person-checks";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>The sources Jamaica's service must report as searched; a missing one makes the check Unavailable.</summary>
    public static readonly IReadOnlyList<string> RequiredSources = ["UN-SANCTIONS", "JCF-WATCHLIST"];

    public static string SourceOf(string source) => $"{Name}/{source.ToUpperInvariant()}";

    public async Task<ScreeningOutcome> ScreenAsync(ScreeningRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(token))
        {
            logger.LogError("Jamaica screening: Business:Screening:Token is not set; screening is reported unavailable");
            return Unavailable(null);
        }

        try
        {
            using var message = new HttpRequestMessage(HttpMethod.Post, Path)
            {
                Content = JsonContent.Create(new PersonCheck(request.SubjectRef, request.GivenNames, request.Surname, request.DateOfBirth, request.Nationality), options: Json),
            };
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Trim());
            using var response = await http.SendAsync(message, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var status = (int)response.StatusCode;
                if (response.StatusCode is HttpStatusCode.TooManyRequests || status >= 500)
                {
                    logger.LogWarning("Jamaica screening answered {Status} for request {RequestId}", status, request.SubjectRef);
                }
                else
                {
                    logger.LogError("Jamaica screening answered {Status} for request {RequestId}", status, request.SubjectRef);
                }
                return Unavailable(null);
            }

            var result = await response.Content.ReadFromJsonAsync<PersonCheckResult>(Json, cancellationToken);
            if (result is null || !string.Equals(result.RequestId, request.SubjectRef, StringComparison.Ordinal) || string.Equals(result.Outcome, "ERROR", StringComparison.OrdinalIgnoreCase))
            {
                logger.LogError("Jamaica screening: no usable result for request {RequestId}", request.SubjectRef);
                return Unavailable(result?.CaseNumber);
            }

            var reported = (result.Sources ?? []).GroupBy(s => s.Name.ToUpperInvariant()).ToDictionary(g => g.Key, g => g.First());
            var sources = RequiredSources
                .Select(name => reported.TryGetValue(name, out var source)
                    ? new ScreeningSourceStatus(SourceOf(name), ScreeningSourceKind.Official, source.Version, source.Reachable && source.Version is { Length: > 0 })
                    : new ScreeningSourceStatus(SourceOf(name), ScreeningSourceKind.Official, null, false))
                .ToList();
            var hits = (result.Matches ?? [])
                .Select(m => new ScreeningHitData(
                    SourceOf(m.Source), ScreeningSourceKind.Official,
                    reported.TryGetValue(m.Source.ToUpperInvariant(), out var s) ? s.Version ?? string.Empty : string.Empty,
                    string.Equals(m.Strength, "STRONG", StringComparison.OrdinalIgnoreCase) ? ScreeningAggregation.HitMatch : ScreeningAggregation.HitPossibleMatch,
                    Math.Clamp(m.Similarity, 0m, 1m),
                    $"source={m.Source.ToUpperInvariant()}; fields={(m.Fields is { Count: > 0 } f ? string.Join(",", f.Select(x => x.ToLowerInvariant()).Order(StringComparer.Ordinal)) : "unspecified")}"))
                .ToList();

            // The service's own outcome must agree with its matches; a MATCH or POSSIBLE_MATCH without any goes to an officer.
            if (hits.Count == 0 && result.Outcome is { } outcome && !string.Equals(outcome, "NO_MATCH", StringComparison.OrdinalIgnoreCase))
            {
                hits.Add(new ScreeningHitData(SourceOf("UNSPECIFIED"), ScreeningSourceKind.Official, string.Empty, ScreeningAggregation.HitPossibleMatch, 0m, $"outcome={outcome.ToUpperInvariant()}"));
            }

            return new ScreeningOutcome(ScreeningAggregation.Combine(sources, hits, result.CaseNumber ?? result.RequestId), sources, hits);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or NotSupportedException)
        {
            logger.LogWarning("Jamaica screening: no usable answer for request {RequestId} ({Error})", request.SubjectRef, e.GetType().Name);
            return Unavailable(null);
        }
    }

    private static ScreeningOutcome Unavailable(string? reference) =>
        new(new CheckResult(CheckKinds.Screening, CheckStatus.Unavailable, CheckResultCodes.Unavailable, reference), [], []);
}
