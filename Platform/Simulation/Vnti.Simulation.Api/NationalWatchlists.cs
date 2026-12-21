using System.Globalization;
using System.Text.Json.Serialization;

namespace Vnti.Simulation.Api;

/// <summary>One person searched in the UN list and one country's national list: the Checks page entries plus the old shortcuts.</summary>
public sealed record NationalWatchlistSearch(string Country, string Surname, bool Down, string UnEdition, string NationalEdition, IReadOnlyList<NationalWatchlistHit> Hits)
{
    public static async Task<NationalWatchlistSearch> RunAsync(
        string country, string? givenNames, string? surname, DateOnly? dateOfBirth, SimulatorState state, ChecksState checks, IChecksStore store, string unBase, string nationalBase, CancellationToken ct)
    {
        var down = state.IsDown("screening") || checks.IsDown(country, ChecksState.Screening);
        var entries = await store.WatchAsync(ct);
        var family = (surname ?? string.Empty).Trim();
        var hits = new List<NationalWatchlistHit>();
        if (!down)
        {
            foreach (var entry in CheckMatcher.Match(entries, country, givenNames, surname, dateOfBirth))
            {
                List<string> on = ["family_name"];
                if (entry.GivenNames is not null)
                {
                    on.Add("first_name");
                }

                if (entry.DateOfBirth is not null)
                {
                    on.Add("birth_date");
                }

                hits.Add(new NationalWatchlistHit(entry.Country is null ? CheckLists.Un : CheckLists.National, entry.Decision, on));
            }

            if (family.Contains("SANCTION", StringComparison.OrdinalIgnoreCase) && hits.All(h => h.List != CheckLists.Un))
            {
                hits.Add(new NationalWatchlistHit(CheckLists.Un, CheckLists.Match, ["family_name", "first_name", "birth_date"]));
            }

            if ((family.Contains("WATCH", StringComparison.OrdinalIgnoreCase) || state.WatchlistAdditions.ContainsKey(family)) && hits.All(h => h.List != CheckLists.National))
            {
                hits.Add(new NationalWatchlistHit(CheckLists.National, CheckLists.Review, ["family_name", "birth_date"]));
            }
        }

        var nationalBaseNow = state.WatchlistAdditions.IsEmpty ? nationalBase : $"{nationalBase}+{state.WatchlistAdditions.Count}";
        return new NationalWatchlistSearch(
            country, family, down,
            CheckMatcher.Edition(entries, null, unBase).Edition,
            CheckMatcher.Edition(entries, country, nationalBaseNow).Edition,
            hits);
    }

    public void Log(ChecksState checks, string reference) =>
        checks.Log(new CheckLogEntry(DateTimeOffset.UtcNow, Country, ChecksState.Screening, Surname, Down ? "unavailable" : Hits.Count == 0 ? "clear" : string.Join(", ", Hits.Select(h => $"{h.List} {h.Decision}")), reference));
}

public sealed record NationalWatchlistHit(string List, string Decision, IReadOnlyList<string> MatchedOn);

/// <summary>
/// SYNTHETIC national screening services of Jamaica and Trinidad and Tobago, the counterparts of the adapter samples in
/// Vnti.Business.Jamaica and Vnti.Business.TrinidadAndTobago (docs/development/country-adapter-sample.md). Both contracts
/// are made up and are not any real Jamaican or Trinidadian system; each is shaped differently on purpose, to show that the
/// adapter, not the node, absorbs the difference. Both read the Checks page lists and keep the old shortcuts, and check only
/// that a credential is sent, not its value.
/// </summary>
public static class NationalWatchlistEndpoints
{
    public const string JamaicaPath = "/jam/screening/v1/person-checks";
    public const string TrinidadPath = "/tto/watchlist/api/search";

    public static void MapNationalWatchlists(this WebApplication app)
    {
        // Jamaica: bearer token, ISO dates, one overall outcome, STRONG or WEAK matches with a similarity 0..1.
        app.MapPost(JamaicaPath, async (HttpRequest http, JmCheck? check, SimulatorState state, ChecksState checks, IChecksStore store, CancellationToken ct) =>
        {
            if (!http.Headers.Authorization.ToString().StartsWith("Bearer ", StringComparison.Ordinal) || http.Headers.Authorization.ToString().Length <= 7)
            {
                return Results.StatusCode(StatusCodes.Status401Unauthorized);
            }

            if (check is null || string.IsNullOrWhiteSpace(check.RequestId) || string.IsNullOrWhiteSpace(check.Surname) || check.DateOfBirth is null)
            {
                return Results.BadRequest(new { error = "requestId, surname and dateOfBirth are required" });
            }

            var search = await NationalWatchlistSearch.RunAsync("JM", check.GivenNames, check.Surname, check.DateOfBirth, state, checks, store, "UN-2026-12-01", "JM-WL-2026-12-10", ct);
            var sources = new List<JmSource>
            {
                new("UN-SANCTIONS", search.Down ? null : search.UnEdition, !search.Down),
                new("JCF-WATCHLIST", search.Down ? null : search.NationalEdition, !search.Down),
            };
            var matches = search.Hits.Select(h => new JmMatch(h.List == CheckLists.Un ? "UN-SANCTIONS" : "JCF-WATCHLIST", h.Decision == CheckLists.Match ? "STRONG" : "WEAK", h.Decision == CheckLists.Match ? 0.96m : 0.7m, h.MatchedOn)).ToList();
            var outcome = search.Down ? "ERROR" : matches.Any(m => m.Strength == "STRONG") ? "MATCH" : matches.Count > 0 ? "POSSIBLE_MATCH" : "NO_MATCH";
            var answer = new JmResult(check.RequestId, $"JMS-{Guid.NewGuid():N}"[..16], outcome, sources, matches);
            search.Log(checks, answer.CaseNumber);
            return Results.Ok(answer);
        });

        // Trinidad and Tobago: client id and secret headers, yyyyMMdd dates, per-list searched flag, EXACT or PARTIAL results.
        app.MapPost(TrinidadPath, async (HttpRequest http, TtSearch? search, SimulatorState state, ChecksState checks, IChecksStore store, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(http.Headers["X-Client-Id"]) || string.IsNullOrWhiteSpace(http.Headers["X-Client-Secret"]))
            {
                return Results.StatusCode(StatusCodes.Status403Forbidden);
            }

            if (search?.Subject?.Name is null || string.IsNullOrWhiteSpace(search.TransactionId)
                || !DateOnly.TryParseExact(search.Subject.Dob, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dob))
            {
                return Results.BadRequest(new { error = "transactionId and subject with name and dob yyyyMMdd are required" });
            }

            var found = await NationalWatchlistSearch.RunAsync("TT", search.Subject.Name.First, search.Subject.Name.Last, dob, state, checks, store, "UN-2026-12-01", "TTPS-2026.12.10", ct);
            var lists = new List<TtList>
            {
                new("UNSC", found.Down ? null : found.UnEdition, !found.Down),
                new("TTPS-WL", found.Down ? null : found.NationalEdition, !found.Down),
            };
            var results = found.Hits.Select(h => new TtResult(h.List == CheckLists.Un ? "UNSC" : "TTPS-WL", h.Decision == CheckLists.Match ? "EXACT" : "PARTIAL", h.Decision == CheckLists.Match ? 98 : 72)).ToList();
            var answer = new TtAnswer(search.TransactionId, lists, results);
            found.Log(checks, search.TransactionId);
            return Results.Ok(answer);
        });
    }

    public sealed record JmCheck(string? RequestId, string? GivenNames, string? Surname, DateOnly? DateOfBirth, string? Nationality);

    public sealed record JmSource(string Name, string? Version, bool Reachable);

    public sealed record JmMatch(string Source, string Strength, decimal Similarity, IReadOnlyList<string> Fields);

    public sealed record JmResult(string RequestId, string CaseNumber, string Outcome, IReadOnlyList<JmSource> Sources, IReadOnlyList<JmMatch> Matches);

    public sealed record TtSearch(string? TransactionId, TtSubject? Subject);

    public sealed record TtSubject(TtName? Name, string? Dob, string? Citizenship);

    public sealed record TtName(string? First, string? Last);

    public sealed record TtAnswer(string TransactionId, IReadOnlyList<TtList> SearchedLists, IReadOnlyList<TtResult> Results);

    public sealed record TtList(string ListId, string? ListDate, bool Searched);

    public sealed record TtResult(string ListId, string MatchCategory, int Percent);
}
