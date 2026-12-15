namespace Vnti.Wallet.App.Services;

// The home service's traveller API as the app reads it (JSON, camelCase). Enumerations arrive as strings.
/// <param name="DeclaresLatestVisit">A non-member national confirms the home country is the member they visited last (ADR-030).</param>
/// <param name="FirstVisit">A non-member national who never visited a member: the home country is the first they will visit (ADR-034).</param>
public sealed record PersonalDetails(string GivenNames, string Surname, DateOnly DateOfBirth, string Nationality, bool? DeclaresLatestVisit = null, bool? FirstVisit = null);

public sealed record DocumentView(Guid Id, string DocumentType, string IssuingCountry, string NumberMasked, DateOnly ExpiresOn, string Status, string ChipStatus, DateTimeOffset AddedAt);

public sealed record EvidenceView(Guid Id, Guid? DocumentId, string Kind, string Outcome, decimal? Confidence, string Provider, DateTimeOffset ObservedAt);

public sealed record ProfileView(Guid TravellerId, string Status, PersonalDetails? Personal, IReadOnlyList<DocumentView> Documents, IReadOnlyList<EvidenceView> Evidence);

public sealed record QuestionDefinition(string Id, string Label, string Kind, bool Required);

public sealed record FeeLineDefinition(string Code, string Label, decimal Amount, string AppliesWhen);

public sealed record Publication(string Description, string Currency, IReadOnlyList<FeeLineDefinition> Fees, IReadOnlyList<QuestionDefinition> Questions, int ValidityDays, int MaxStayDays, bool ExpediteAvailable);

public sealed record CatalogueItem(string Destination, string ProductCode, int Version, string Name, Publication Publication);

public sealed record FeeLineQuote(string Code, string Label, decimal Amount, string? Recipient, bool Exempted);

public sealed record FeeQuote(string Currency, IReadOnlyList<FeeLineQuote> Lines, decimal Total);

public sealed record InformationRequestView(Guid Id, string Question, DateTimeOffset RespondBy);

public sealed record DraftView(
    Guid Id,
    Guid SubmissionId,
    string Destination,
    string ProductCode,
    int ProductVersion,
    bool Expedited,
    string Status,
    string? ApplicationNumber,
    string? NextAction,
    FeeQuote? Quote,
    string? CheckoutUrl,
    InformationRequestView? InformationRequest,
    DateTimeOffset? ValidUntil,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string? WalletOffer,
    bool Priority = false,
    Guid? RenewsDraftId = null,
    string? IdentityCheckUrl = null);

/// <summary>ADR-028: one destination on the combined card; its authorisation stays signed by that destination.</summary>
public sealed record CardDestination(string Destination, string ProductCode, string? AuthorisationReference, DateTimeOffset? ValidUntil, bool FastTrack, string? FastTrackLanes);

/// <summary>ADR-028: every valid authorisation in one view (no central hub-signed combined credential).</summary>
public sealed record CombinedCard(
    string GivenNames,
    string Surname,
    DateOnly DateOfBirth,
    string Nationality,
    string? DocumentIssuingCountry,
    string? DocumentNumberMasked,
    DateOnly? DocumentExpiresOn,
    IReadOnlyList<CardDestination> Destinations,
    string? HomeAttestationCountry,
    DateTimeOffset? HomeAttestationExpiresAt,
    DateTimeOffset GeneratedAt,
    IssuedCard? Card = null);

/// <summary>ADR-035: one printed card order; Status is Requested, Submitted, Printed, Dispatched, Delivered or Failed.</summary>
public sealed record CardPrintOrder(Guid Id, int CardVersion, string Reason, string Status, string? Detail, DateTimeOffset RequestedAt, DateTimeOffset UpdatedAt);

/// <summary>ADR-035: the traveller's pre-clearance card issued by the home service.</summary>
public sealed record IssuedCard(string CardNumber, int CardVersion, string HomeCountry, string Status, DateTimeOffset IssuedAt, DateTimeOffset ValidUntil, bool PhysicalCards, bool CanReprint, IReadOnlyList<CardPrintOrder> PrintOrders);

/// <param name="SealedAnswers">ADR-037: the answers sealed in the app to the destination node's key, in place of <paramref name="Answers"/>.</param>
public sealed record SubmissionItem(string Destination, string ProductCode, bool Expedited, Dictionary<string, string> Answers, bool Priority = false, string? SealedAnswers = null);

/// <summary>ADR-037: one destination node's key for sealed answers, with its root-signed trust entry.</summary>
public sealed record AnswerKeyView(string Country, string KeyId, System.Text.Json.Nodes.JsonObject Jwk, string SignedEntry);

/// <summary>ADR-037: whether the home country sends answers sealed, and each destination's key.</summary>
public sealed record AnswerKeys(bool SealedAnswers, IReadOnlyList<AnswerKeyView> Keys);

/// <summary>EF.SOD and DG1, base64, as the home service's verify-identity request takes them (ADR-027).</summary>
public sealed record ChipDataInput(string Sod, Dictionary<int, string> DataGroups);

/// <summary>ADR-041: a declared trip; status is checking, clear or actionNeeded, with reason codes.</summary>
public sealed record TripView(
    Guid Id,
    Guid DraftId,
    string Destination,
    string? ApplicationNumber,
    string Mode,
    string? Carrier,
    string? ServiceNumber,
    DateOnly ArrivalDate,
    string? BookingReference,
    string Status,
    IReadOnlyList<string> Reasons,
    DateTimeOffset? CheckedAt,
    DateTimeOffset CreatedAt);
