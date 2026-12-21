using System.Text.Json.Serialization;

namespace Vnti.Business.Jordan.Screening;

// SYNTHETIC CONTRACT. This is not the interface of any real Jordanian system: it was made up to show how a country
// adapter maps a national system's own request and response to the VNTI screening port. When Jordan supplies the
// specification of its real watchlist service, replace these records and the mapping in JordanWatchlistScreeningProvider;
// nothing outside this project changes.

/// <summary>The inquiry the synthetic Jordanian watchlist service takes (POST jor/watchlist/v2/inquiries).</summary>
internal sealed record WatchlistInquiry(
    [property: JsonPropertyName("inquiry_ref")] string InquiryRef,
    [property: JsonPropertyName("person")] WatchlistPerson Person,
    [property: JsonPropertyName("lists")] IReadOnlyList<string> Lists);

/// <summary>Names in Latin script as printed in the passport MRZ; the birth date in the service's own day/month/year form.</summary>
internal sealed record WatchlistPerson(
    [property: JsonPropertyName("first_name_latin")] string FirstNameLatin,
    [property: JsonPropertyName("family_name_latin")] string FamilyNameLatin,
    [property: JsonPropertyName("birth_date")] string BirthDate,
    [property: JsonPropertyName("nationality")] string Nationality);

internal sealed record WatchlistAnswer(
    [property: JsonPropertyName("inquiry_ref")] string? InquiryRef,
    [property: JsonPropertyName("service_ref")] string? ServiceRef,
    [property: JsonPropertyName("lists")] IReadOnlyList<WatchlistListStatus>? Lists,
    [property: JsonPropertyName("candidates")] IReadOnlyList<WatchlistCandidate>? Candidates);

/// <summary>One list the service consulted. <see cref="Status"/> is OK, or DOWN when the list could not be searched.</summary>
internal sealed record WatchlistListStatus(
    [property: JsonPropertyName("code")] string Code,
    [property: JsonPropertyName("edition")] string? Edition,
    [property: JsonPropertyName("status")] string Status);

/// <summary>One candidate record. <see cref="Decision"/> is HIT (the service confirms) or REVIEW (a person must look); score 0 to 100.</summary>
internal sealed record WatchlistCandidate(
    [property: JsonPropertyName("list")] string List,
    [property: JsonPropertyName("decision")] string Decision,
    [property: JsonPropertyName("score")] int Score,
    [property: JsonPropertyName("matched_on")] IReadOnlyList<string>? MatchedOn);
