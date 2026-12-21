using System.Globalization;
using System.Text.Json.Serialization;

namespace Vnti.Simulation.Api;

/// <summary>
/// SYNTHETIC Jordanian watchlist service, the counterpart of the worked adapter sample in Vnti.Business.Jordan
/// (docs/development/country-adapter-sample.md). Its contract is made up and is not any real Jordanian system. It answers
/// like the generic screening simulator so demo results stay the same: a surname containing SANCTION is a HIT on the UN
/// list, WATCH (or a surname added through POST /screening/v1/watchlist) is a REVIEW on the national list, and switching
/// "screening" off reports both lists DOWN. It only checks that an API key is sent, not its value.
/// </summary>
public static class JordanWatchlistEndpoints
{
    public const string Path = "/jor/watchlist/v2/inquiries";

    public static void MapJordanWatchlist(this WebApplication app)
    {
        app.MapPost(Path, (HttpRequest http, JoInquiry? inquiry, SimulatorState state) =>
        {
            if (string.IsNullOrWhiteSpace(http.Headers["X-Api-Key"]))
            {
                return Results.StatusCode(StatusCodes.Status401Unauthorized);
            }

            if (inquiry?.Person is null || string.IsNullOrWhiteSpace(inquiry.InquiryRef) || inquiry.Lists is not { Count: > 0 }
                || !DateOnly.TryParseExact(inquiry.Person.BirthDate, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            {
                return Results.BadRequest(new { error = "inquiry_ref, person with birth_date dd/MM/yyyy and lists are required" });
            }

            var down = state.IsDown("screening");
            var surname = inquiry.Person.FamilyNameLatin?.Trim() ?? string.Empty;
            var nationalEdition = state.WatchlistAdditions.IsEmpty ? "JO-NAT-2026.50" : $"JO-NAT-2026.50+{state.WatchlistAdditions.Count}";
            var lists = inquiry.Lists.Select(code => code.ToUpperInvariant()).Distinct().Select(code => code switch
            {
                "UN" => new JoList(code, down ? null : "UN-2026-12-01", down ? "DOWN" : "OK"),
                "NATIONAL" => new JoList(code, down ? null : nationalEdition, down ? "DOWN" : "OK"),
                _ => new JoList(code, null, "DOWN"),
            }).ToList();

            var candidates = new List<JoCandidate>();
            if (!down && lists.Any(l => l.Code == "UN") && surname.Contains("SANCTION", StringComparison.OrdinalIgnoreCase))
            {
                candidates.Add(new JoCandidate("UN", "HIT", 97, ["family_name", "first_name", "birth_date"]));
            }

            if (!down && lists.Any(l => l.Code == "NATIONAL") && (surname.Contains("WATCH", StringComparison.OrdinalIgnoreCase) || state.WatchlistAdditions.ContainsKey(surname)))
            {
                candidates.Add(new JoCandidate("NATIONAL", "REVIEW", 71, ["family_name", "birth_date"]));
            }

            return Results.Ok(new JoAnswer(inquiry.InquiryRef, $"JOWL-{Guid.NewGuid():N}"[..17], lists, candidates));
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
