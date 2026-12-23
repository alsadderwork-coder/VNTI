namespace Vnti.Wallet.App.Services;

// The home service's traveller API as the app reads it (JSON, camelCase). Enumerations arrive as strings.
/// <param name="DeclaresLatestVisit">A non-member national confirms the home country is the member they visited last (ADR-030).</param>
/// <param name="FirstVisit">A non-member national who never visited a member: the home country is the first they will visit (ADR-034).</param>
public sealed record PersonalDetails(string GivenNames, string Surname, DateOnly DateOfBirth, string Nationality, bool? DeclaresLatestVisit = null, bool? FirstVisit = null);

public sealed record DocumentView(Guid Id, string DocumentType, string IssuingCountry, string NumberMasked, DateOnly ExpiresOn, string Status, string ChipStatus, DateTimeOffset AddedAt);

public sealed record EvidenceView(Guid Id, Guid? DocumentId, string Kind, string Outcome, decimal? Confidence, string Provider, DateTimeOffset ObservedAt);

public sealed record ProfileView(Guid TravellerId, string Status, PersonalDetails? Personal, IReadOnlyList<DocumentView> Documents, IReadOnlyList<EvidenceView> Evidence);

/// <summary>A destination's question; a choice question answers with a code from the product's lookup (ADR-042).</summary>
public sealed record QuestionDefinition(string Id, string Label, string Kind, bool Required, Dictionary<string, string>? Labels = null, Dictionary<string, string>? Hint = null, string? Lookup = null);

public sealed record LookupOption(string Code, Dictionary<string, string> Label);

public sealed record FeeLineDefinition(
    string Code,
    string Label,
    decimal Amount,
    string AppliesWhen,
    string? Recipient = null,
    IReadOnlyList<string>? ExemptNationalities = null,
    Dictionary<string, string>? Labels = null,
    Dictionary<string, string>? Description = null);

/// <summary>ADR-040: a document the destination asks for with the application.</summary>
public sealed record AttachmentRequirement(string Code, Dictionary<string, string> Label, Dictionary<string, string>? Hint = null, bool Required = true, IReadOnlyList<string>? MediaTypes = null, int MaxSizeKb = 2048)
{
    public IReadOnlyList<string> Accepted => MediaTypes is { Count: > 0 } ? MediaTypes : ["application/pdf", "image/jpeg", "image/png"];
}

public sealed record FaqItem(Dictionary<string, string> Question, Dictionary<string, System.Text.Json.JsonElement> Answer);

/// <summary>ADR-040: what the destination tells travellers about the service; rich text is ProseMirror JSON per language.</summary>
public sealed record ServiceContent(
    Dictionary<string, string>? Summary = null,
    Dictionary<string, System.Text.Json.JsonElement>? Eligibility = null,
    Dictionary<string, System.Text.Json.JsonElement>? HowToApply = null,
    Dictionary<string, System.Text.Json.JsonElement>? Processing = null,
    IReadOnlyList<FaqItem>? Faq = null);

/// <summary>ADR-040: the operator's platform fee when the version was published; indicative.</summary>
public sealed record PlatformFeeSnapshot(string Label, decimal Amount, decimal? ExpeditedAmount, string ScheduleVersion);

public sealed record Publication(
    string Description,
    string Currency,
    IReadOnlyList<FeeLineDefinition> Fees,
    IReadOnlyList<QuestionDefinition> Questions,
    int ValidityDays,
    int MaxStayDays,
    bool ExpediteAvailable,
    string? Kind = null,
    ServiceContent? Content = null,
    IReadOnlyList<AttachmentRequirement>? Attachments = null,
    int? MaxEntries = null,
    PlatformFeeSnapshot? PlatformFee = null,
    string? DefaultLanguage = null,
    IReadOnlyList<string>? TravelDocuments = null,
    Dictionary<string, List<LookupOption>>? Lookups = null);

public sealed record CatalogueItem(string Destination, string ProductCode, int Version, string Name, Publication Publication);

public sealed record FeeLineQuote(string Code, string Label, decimal Amount, string? Recipient, bool Exempted);

public sealed record FeeQuote(string Currency, IReadOnlyList<FeeLineQuote> Lines, decimal Total);

/// <summary>O37: a destination's request for information; it may ask for named documents and a form from its library.</summary>
public sealed record InformationRequestView(Guid Id, string Question, DateTimeOffset RespondBy, IReadOnlyList<RequestedDocumentView>? Documents = null, InformationFormView? Form = null);

public sealed record RequestedDocumentView(string Name, bool Required = true);

/// <summary>O37: the form as it was when the officer asked (a snapshot), with the lookups its lists use.</summary>
public sealed record InformationFormView(string Code, Dictionary<string, string>? Name, FormLayoutView Layout, string DefaultLanguage, Dictionary<string, List<LookupOption>>? Lookups = null);

public sealed record FormLayoutView(IReadOnlyList<FormRowView> Rows)
{
    /// <summary>Every control in reading order: row by row, column by column, a column's nested rows after its controls.</summary>
    public IEnumerable<FormControlView> Controls() => Walk(Rows);

    private static IEnumerable<FormControlView> Walk(IReadOnlyList<FormRowView>? rows)
    {
        foreach (var column in (rows ?? []).SelectMany(r => r.Columns ?? []))
        {
            foreach (var control in column.Controls ?? [])
            {
                yield return control;
            }

            foreach (var nested in Walk(column.Rows))
            {
                yield return nested;
            }
        }
    }
}

public sealed record FormRowView(string Id, IReadOnlyList<FormColumnView> Columns);

public sealed record FormColumnView(string Id, IReadOnlyList<FormControlView> Controls, IReadOnlyList<FormRowView>? Rows = null);

public sealed record FormControlView(string Id, string Kind, Dictionary<string, string> Label, Dictionary<string, string>? Hint = null, bool Required = false, string? Lookup = null);

/// <summary>O37: one file sent with an answer; its code is the requested document's (rfi-1, rfi-2, ...).</summary>
public sealed record ReplyFile(string Code, string FileName, string MediaType, string ContentBase64);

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
    string? IdentityCheckUrl = null,
    string Role = "Destination",
    bool Prepaid = false,
    string? DecisionReason = null,
    Dictionary<string, string>? DecisionReasonLabel = null,
    string? DecisionNote = null);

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
    DateTimeOffset GeneratedAt,
    IssuedCard? Card = null);

/// <summary>ADR-035: one printed card order; Status is Requested, Submitted, Printed, Dispatched, Delivered or Failed.</summary>
public sealed record CardPrintOrder(Guid Id, int CardVersion, string Reason, string Status, string? Detail, DateTimeOffset RequestedAt, DateTimeOffset UpdatedAt);

/// <summary>ADR-035: the traveller's pre-clearance card issued by the home service.</summary>
public sealed record IssuedCard(string CardNumber, int CardVersion, string HomeCountry, string Status, DateTimeOffset IssuedAt, DateTimeOffset ValidUntil, bool PhysicalCards, bool CanReprint, IReadOnlyList<CardPrintOrder> PrintOrders);

/// <param name="SealedAnswers">ADR-037: the answers sealed in the app to the destination node's key, in place of <paramref name="Answers"/>.</param>
public sealed record SubmissionItem(string Destination, string ProductCode, bool Expedited, Dictionary<string, string> Answers, bool Priority = false, string? SealedAnswers = null, bool Primary = false);

/// <summary>
/// ADR-049: who decides first. "home": the traveller's own country approves first (one payment to it when its
/// payment mode is "single"); "primary": the traveller names one of the chosen countries; "none": every country at once.
/// </summary>
public sealed record FirstApprovalPreview(string Kind, string? Country, string? ProductCode, string? ProductName, Publication? Publication = null);

/// <summary>ADR-037: one destination node's key for sealed answers, with its root-signed trust entry.</summary>
public sealed record AnswerKeyView(string Country, string KeyId, System.Text.Json.Nodes.JsonObject Jwk, string SignedEntry);

/// <summary>ADR-037: whether the home country sends answers sealed, and each destination's key.</summary>
public sealed record AnswerKeys(bool SealedAnswers, IReadOnlyList<AnswerKeyView> Keys);

/// <summary>EF.SOD and DG1, base64, as the home service's verify-identity request takes them (ADR-027).</summary>
public sealed record ChipDataInput(string Sod, Dictionary<int, string> DataGroups, string? AuthenticityToken = null, string? ActiveAuthenticationSignature = null, string? ChipAuthenticationResponse = null);

/// <summary>ADR-063: the home service's challenge for the chip being read (base64 fields).</summary>
public sealed record ChipChallengeView(string Token, string? ActiveAuthenticationChallenge, ChipAuthenticationChallengeView? ChipAuthentication);

public sealed record ChipAuthenticationChallengeView(string Protocol, int? KeyId, string EphemeralPublicKey, string Command);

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
    DateTimeOffset CreatedAt,
    DateTimeOffset? DepartureAt = null,
    string? Purpose = null,
    int? StayDays = null,
    bool IdentityRechecked = false);

/// <summary>ADR-063: a granted authorisation trip clearance can be asked under, with the destination's window, longest stay and purposes.</summary>
public sealed record TripClearanceOption(Guid DraftId, string Destination, string? ApplicationNumber, int WindowHours, int MaxStayDays, IReadOnlyList<LookupOption> Purposes);

/// <summary>ADR-040: one document the traveller uploaded for a destination's service.</summary>
public sealed record AttachmentView(Guid Id, string Destination, string ProductCode, string RequirementCode, string FileName, string MediaType, int SizeBytes, Guid? DraftId, DateTimeOffset UploadedAt, DateTimeOffset? SentAt);

/// <summary>
/// ADR-049, ADR-051: the traveller's application: who decides first, how it is paid, and one line per country. Only one
/// is open at a time; countries are added to it and it is renewed as a whole.
/// </summary>
public sealed record SubmissionView(
    Guid Id,
    string FirstApproval,
    string FirstApprover,
    string PaymentMode,
    string Status,
    DateTimeOffset? CompletedAt,
    DateTimeOffset? CardReleasedAt,
    DateTimeOffset CreatedAt,
    IReadOnlyList<DraftView> Applications,
    bool Open = false,
    DateTimeOffset? ApprovedUntil = null);

/// <summary>ADR-051: a member country as published to every home: whether it takes applications and hosts citizens of non-members.</summary>
public sealed record CountryProfileView(string Country, string Participation, string? NationalityCode, bool? AcceptsNonMemberNationals = null);

