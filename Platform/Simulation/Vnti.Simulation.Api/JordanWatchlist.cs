using System.Globalization;
using System.Text.Json.Serialization;

namespace Vnti.Simulation.Api;

/// <summary>
/// SYNTHETIC Jordanian watchlist service, the counterpart of the worked adapter sample in Vnti.Business.Jordan
/// (docs/development/country-adapter-sample.md). Its contract is made up and is not any real Jordanian system. It answers
/// from the Checks page (/checks: the shared UN list and Jordan's national list), and like the generic screening simulator
/// for the old shortcuts: a surname containing SANCTION is a HIT on the UN list, WATCH (or a surname added through
/// POST /screening/v1/watchlist) is a REVIEW on the national list. Switching "screening" off, for every country or for
/// Jordan, reports both lists DOWN. It only checks that an API key is sent, not its value.
/// </summary>
public static class JordanWatchlistEndpoints
{
    public const string Path = "/jor/watchlist/v2/inquiries";

    public static void MapJordanWatchlist(this WebApplication app)
    {
        app.MapPost(Path, async (HttpRequest http, JoInquiry? inquiry, SimulatorState state, ChecksState checks, IChecksStore store, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(http.Headers["X-Api-Key"]))
            {
                return Results.StatusCode(StatusCodes.Status401Unauthorized);
            }

            if (inquiry?.Person is null || string.IsNullOrWhiteSpace(inquiry.InquiryRef) || inquiry.Lists is not { Count: > 0 }
                || !DateOnly.TryParseExact(inquiry.Person.BirthDate, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var birthDate))
            {
                return Results.BadRequest(new { error = "inquiry_ref, person with birth_date dd/MM/yyyy and lists are required" });
            }

            var search = await NationalWatchlistSearch.RunAsync("JO", inquiry.Person.FirstNameLatin, inquiry.Person.FamilyNameLatin, birthDate, state, checks, store, "UN-2026-12-01", "JO-NAT-2026.50", ct);
            var lists = inquiry.Lists.Select(code => code.ToUpperInvariant()).Distinct().Select(code => code switch
            {
                CheckLists.Un => new JoList(code, search.Down ? null : search.UnEdition, search.Down ? "DOWN" : "OK"),
                CheckLists.National => new JoList(code, search.Down ? null : search.NationalEdition, search.Down ? "DOWN" : "OK"),
                _ => new JoList(code, null, "DOWN"),
            }).ToList();

            var candidates = search.Hits
                .Where(h => lists.Any(l => l.Code == h.List))
                .Select(h => new JoCandidate(h.List, h.Decision == CheckLists.Match ? "HIT" : "REVIEW", h.Decision == CheckLists.Match ? 97 : 71, h.MatchedOn))
                .ToList();
            var answer = new JoAnswer(inquiry.InquiryRef, $"JOWL-{Guid.NewGuid():N}"[..17], lists, candidates);
            search.Log(checks, answer.ServiceRef);
            return Results.Ok(answer);
        });
    }

    public sealed record JoInquiry(
        [property: JsonPropertyName("inquiry_ref")] string? InquiryRef,
        [property: JsonPropertyName("person")] JoPerson? Person,
        [property: JsonPropertyName("lists")] IReadOnlyList<string>? Lists);

    public sealed record JoPerson(
        [property: JsonPropertyName("first_name_latin")] string? FirstNameLatin,
        [property: JsonPropertyName("family_name_latin")] string? FamilyNameLatin,
        [property: JsonPropertyName("birth_date")] string? BirthDate,
        [property: JsonPropertyName("nationality")] string? Nationality);

    public sealed record JoAnswer(
        [property: JsonPropertyName("inquiry_ref")] string InquiryRef,
        [property: JsonPropertyName("service_ref")] string ServiceRef,
        [property: JsonPropertyName("lists")] IReadOnlyList<JoList> Lists,
        [property: JsonPropertyName("candidates")] IReadOnlyList<JoCandidate> Candidates);

    public sealed record JoList(
        [property: JsonPropertyName("code")] string Code,
        [property: JsonPropertyName("edition")] string? Edition,
        [property: JsonPropertyName("status")] string Status);

    public sealed record JoCandidate(
        [property: JsonPropertyName("list")] string List,
        [property: JsonPropertyName("decision")] string Decision,
        [property: JsonPropertyName("score")] int Score,
        [property: JsonPropertyName("matched_on")] IReadOnlyList<string> MatchedOn);
}
