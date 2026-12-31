using System.Text.Json;
using Vnti.Wallet.Core.Texts;

namespace Vnti.Wallet.Core.Traveller;

// The home service's traveller API as the app reads it (JSON, camelCase). Enumerations arrive as strings.

/// <param name="FullName">ADR-083: the name as written in the passport, in one field; its parts are for the officers.</param>
public sealed record PersonalDetails(string GivenNames, string Surname, DateOnly DateOfBirth, string Nationality, string? FullName = null)
{
    public string Name => FullName ?? $"{GivenNames} {Surname}".Trim();
}

/// <summary>What the traveller saves (ADR-063): with the number of a residence permit this country issued, or none.</summary>
public sealed record PersonalInput(string FullName, DateOnly DateOfBirth, string Nationality, string? ResidencePermitNumber = null);

/// <param name="Number">The full number, only for the owner's document in use, so the form can show what was typed.</param>
/// <param name="WithoutChip">ADR-079: the traveller said this passport has no chip; an officer checks a picture of its page.</param>
/// <param name="ChipUnreadable">ADR-083: the passport has a chip, but no phone could read it; the same officer check.</param>
/// <param name="ChipRead">ADR-083: the chip was read and is not asked for again.</param>
/// <param name="NameShortened">ADR-083: the chip had no room for the whole name, so the traveller writes it in full.</param>
public sealed record DocumentView(Guid Id, string DocumentType, string IssuingCountry, string NumberMasked, DateOnly ExpiresOn, string Status, string ChipStatus, DateTimeOffset AddedAt, string? Number = null, bool WithoutChip = false, bool HasPagePicture = false,
    bool ChipUnreadable = false, bool ChipRead = false, bool NameShortened = false);

/// <param name="IssuingCountry">Not asked for a passport, which says it itself (ADR-083).</param>
public sealed record DocumentInput(string DocumentType, string? IssuingCountry, string Number, DateOnly ExpiresOn, bool WithoutChip = false, bool ChipUnreadable = false);

public sealed record DocumentTypeView(string Code, string Label, bool TravelDocument);

/// <param name="Mismatches">ADR-063: the typed details the passport does not show (surname, givenNames, dateOfBirth, nationality).</param>
/// <param name="ReasonCode">ADR-077: why the check did not pass, as far as the traveller may know.</param>
/// <param name="Informative">ADR-083: it does not stop the traveller, so it is no reason to give them.</param>
public sealed record EvidenceView(Guid Id, Guid? DocumentId, string Kind, string Outcome, decimal? Confidence, string Provider, DateTimeOffset ObservedAt, IReadOnlyList<string>? Mismatches = null, string? ReasonCode = null, bool Informative = false);

public sealed record NameView(Guid Id, string Script, string Purpose, string GivenNames, string Surname);

public sealed record NameInput(string Script, string Purpose, string GivenNames, string Surname, string? TransliterationScheme = null);

/// <summary>ADR-051: sent only to a destination whose service asks for it.</summary>
/// <param name="CityCode">ADR-098: the city as listed by a member country; none for a typed one.</param>
/// <param name="CityNotListed">ADR-098: the traveller's city is not in the member country's list, so it was typed.</param>
public sealed record ContactDetails(string? AddressLine1, string? AddressLine2, string? City, string? Region, string? PostalCode, string? Country, string? Phone, string? CityCode = null, bool CityNotListed = false);

/// <summary>ADR-098: one city of a member country's list, with its names by language.</summary>
public sealed record City(string Code, Dictionary<string, string> Name);

/// <param name="Status">employed, selfEmployed, investor, unemployed, retired or student; absent on older records (employed).</param>
public sealed record EmployerDetails(string Organisation, string Role, string Country, string? RegistrationNumber = null, string? Status = null);

/// <summary>ADR-076: the passport photo or the selfie of the identity check, as the officers see it.</summary>
public sealed record PhotoView(string Kind, DateTimeOffset TakenAt);

/// <summary>ADR-079: the officer's check of a passport without a chip, with the note to the traveller.</summary>
public sealed record PassportCheckView(string Status, DateTimeOffset SentAt, DateTimeOffset? DecidedAt, string? Note);

/// <summary>ADR-061: the residence permit this country's register confirmed (number masked).</summary>
public sealed record ResidenceView(string Country, string PermitNumberMasked, DateOnly ValidUntil);

public sealed record ProfileView(
    Guid TravellerId,
    string Status,
    PersonalDetails? Personal,
    IReadOnlyList<DocumentView> Documents,
    IReadOnlyList<EvidenceView> Evidence,
    IReadOnlyList<NameView>? Names = null,
    string? VettingBasis = null,
    string? RegisteredNationality = null,
    ContactDetails? Contact = null,
    IReadOnlyList<PhotoView>? Photos = null,
    PassportCheckView? PassportCheck = null,
    ResidenceView? Residence = null,
    bool IdentityCheckDue = false,
    bool? CheckPassed = null,
    string? RegisteredName = null);

/// <summary>ADR-079: who is signed in, and whether an application was sent; the app's menu follows it.</summary>
public sealed record TravellerSessionView(Guid Id, string Email, string? DisplayName, bool Applied);

public sealed record FinancialIssueView(string Code, string Detail);

public sealed record FinancialAssertionsView(string? Currency, decimal? AverageBalance);

/// <summary>FR-FIN: a bank statement, payslip or salary certificate in the traveller's vault, with what was read from it.</summary>
public sealed record FinancialDocumentView(Guid Id, string Method, string FileName, string Status, string? DocumentClass, IReadOnlyList<FinancialIssueView> Issues, FinancialAssertionsView? Assertions, DateTimeOffset UploadedAt, string? MediaType = null);

/// <summary>FR-AUD-011: one line of the record of who received the traveller's data.</summary>
public sealed record DisclosureView(DateTimeOffset At, string RecipientKind, string Recipient, string Destination, string Purpose, IReadOnlyList<string> Fields, string? LegalBasis = null, string? Note = null);

public sealed record DataRequestView(Guid Id, string Kind, string Status, string Reason, PersonalDetails? Proposed, DateTimeOffset CreatedAt, string? DecisionNote, DateTimeOffset? DecidedAt, DateTimeOffset? ErasureDueAt);

/// <summary>ADR-073: the shared home page content the operator publishes, as this country shows it.</summary>
public sealed record SharedContentView(int Version, SharedContent Content);

public sealed record SharedContent(SharedText? Hero = null, IReadOnlyList<SharedText>? Steps = null, IReadOnlyList<SharedQuestion>? Questions = null, IReadOnlyList<SharedText>? Notices = null, JsonElement? PotentialCountries = null, SharedTerms? Terms = null);

/// <summary>ADR-098: the terms the operator published, and the version a consent names.</summary>
public sealed record SharedTerms(Dictionary<string, string>? Text = null, int Version = 0);

public sealed record SharedText(Dictionary<string, string>? Title = null, Dictionary<string, string>? Subtitle = null, Dictionary<string, string>? Text = null, string? Level = null);

public sealed record SharedQuestion(Dictionary<string, string>? Question = null, Dictionary<string, string>? Answer = null);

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
    Dictionary<string, string>? Description = null,
    decimal? TaxRatePercent = null);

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
    Dictionary<string, List<LookupOption>>? Lookups = null,
    int? ReconsiderationDays = null,
    string? FinancialEvidence = null,
    DecisionTargets? Targets = null,
    string? FirstApproval = null,
    ServiceBenefits? Benefits = null,
    IdentityNeeds? Identity = null,
    string? NationalAuthorisation = null,
    IReadOnlyList<ApplicantFormView>? Forms = null,
    bool? PaymentRequired = null)
{
    public bool TakesFinancialFiles => FinancialEvidence is "optional" or "required";
}

public sealed record DecisionTargets(int? StandardHours, int? ExpeditedHours);

public sealed record ServiceBenefits(bool FastTrackLanes);

/// <summary>Whether the service asks for the employer, and whether it needs it.</summary>
public sealed record IdentityNeeds(bool Employer = false, bool EmployerRequired = false, bool Address = false, bool AddressRequired = false);

/// <summary>ADR-059: the form a country set for the nationalities it lists, or for every other one when it lists none.</summary>
public sealed record ApplicantFormView(string Code, IReadOnlyList<string>? Nationalities = null, Dictionary<string, string>? Name = null, FormLayoutView? Layout = null);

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

/// <param name="Answers">ADR-083: what the traveller answered, only while the application is a draft and never when sealed.</param>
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
    string? DecisionNote = null,
    string? CredentialJws = null,
    Dictionary<string, string>? Answers = null,
    InformationAnswerView? InformationAnswer = null,
    DateTimeOffset? SuspendedUntil = null,
    DateTimeOffset? ReinstatedAt = null);

/// <summary>ADR-092: the traveller's answer to an information request, to read back. It cannot be changed.</summary>
public sealed record InformationAnswerView(Guid RequestId, string Question, string? Response, IReadOnlyList<AnsweredField> Answers, IReadOnlyList<string> Files, DateTimeOffset SentAt);

public sealed record AnsweredField(string Label, string Value);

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
public sealed record CardPrintOrder(Guid Id, int CardVersion, string Reason, string Status, string? Detail, DateTimeOffset RequestedAt, DateTimeOffset UpdatedAt, CardDelivery? Delivery = null);

/// <summary>ADR-082: where a printed card goes; the country as an alpha-3 code.</summary>
public sealed record CardDelivery(string AddressLine1, string City, string Country);

/// <summary>ADR-082: the link that adds the card to the phone's wallet.</summary>
public sealed record PhoneWalletLink(string Url);

/// <param name="OrderBlocked">ADR-082: why no printed card can be ordered now: <c>undecided</c> or <c>open-order</c>.</param>
/// <summary>ADR-035: the traveller's pre-clearance card issued by the home service.</summary>
public sealed record IssuedCard(string CardNumber, int CardVersion, string HomeCountry, string Status, DateTimeOffset IssuedAt, DateTimeOffset ValidUntil, bool PhysicalCards, bool CanOrder, IReadOnlyList<CardPrintOrder> PrintOrders, string? OrderBlocked = null, bool PhoneWallet = false, string? Photo = null);

/// <param name="SealedAnswers">ADR-037: the answers sealed in the app to the destination node's key, in place of <paramref name="Answers"/>.</param>
public sealed record SubmissionItem(string Destination, string ProductCode, bool Expedited, Dictionary<string, string> Answers, bool Priority = false, string? SealedAnswers = null, bool Primary = false, string? TravelDocument = null);

/// <summary>
/// ADR-049: who decides first. "home": the traveller's own country approves first (one payment to it when its
/// payment mode is "single"); "primary": the traveller names one of the chosen countries; "none": every country at once.
/// </summary>
public sealed record FirstApprovalPreview(string Kind, string? Country, string? ProductCode, string? ProductName, Publication? Publication = null, IReadOnlyList<string>? NeedsInPersonCheck = null);

/// <summary>ADR-037: one destination node's key for sealed answers, with its root-signed trust entry.</summary>
public sealed record AnswerKeyView(string Country, string KeyId, System.Text.Json.Nodes.JsonObject Jwk, string SignedEntry);

/// <summary>ADR-037: whether the home country sends answers sealed, and each destination's key.</summary>
public sealed record AnswerKeys(bool SealedAnswers, IReadOnlyList<AnswerKeyView> Keys);

/// <summary>EF.SOD and DG1, base64, as the home service's verify-identity request takes them (ADR-027).</summary>
public sealed record ChipDataInput(string Sod, Dictionary<int, string> DataGroups, string? AuthenticityToken = null, string? ActiveAuthenticationSignature = null, string? ChipAuthenticationResponse = null);

/// <summary>ADR-063: the home service's challenge for the chip being read (base64 fields).</summary>
public sealed record ChipChallengeView(string Token, string? ActiveAuthenticationChallenge, ChipAuthenticationChallengeView? ChipAuthentication);

public sealed record ChipAuthenticationChallengeView(string Protocol, int? KeyId, string EphemeralPublicKey, string Command);

/// <summary>ADR-041: a declared trip; status is checking, clear, actionNeeded (with reason codes), cancelled or, ADR-087, waitingEntryRight with the entry right it waits for.</summary>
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
    DateOnly? DepartureDate = null,
    string? Purpose = null,
    int? StayDays = null,
    bool IdentityRechecked = false,
    TravellerEntryRight? EntryRight = null);

/// <summary>ADR-063: a granted authorisation trip clearance can be asked under, with the destination's window, longest stay and purposes.</summary>
public sealed record TripClearanceOption(Guid DraftId, string Destination, string? ApplicationNumber, int WindowHours, int MaxStayDays, IReadOnlyList<LookupOption> Purposes,
    IReadOnlyList<EntryTypeOffer>? EntryTypes = null, IReadOnlyList<TravellerEntryRight>? EntryRights = null, bool EntryRightReady = true, TripPassportView? Passport = null);

/// <summary>ADR-093: the passport of the approval, with which the trip is asked for.</summary>
/// <param name="Replaced">The profile holds another passport now, so the approval must be linked to it first.</param>
public sealed record TripPassportView(string Number, string FullName, string IssuingCountry, DateOnly ExpiresOn, bool Replaced);

/// <summary>ADR-074: an entry type the destination offers this nationality at trip time.</summary>
public sealed record EntryTypeOffer(string Code, Dictionary<string, string> Label, decimal Fee, string Currency, int StayDays, Dictionary<string, string>? Description = null, int? Entries = null, int? ValidDays = null);

/// <summary>ADR-074: an entry right the traveller asked for; status is requested, payment-required, applying, issued, refused, used-up or expired.</summary>
public sealed record TravellerEntryRight(Guid Id, Guid DraftId, string Destination, string TypeCode, string Status, string? Number, string? CheckoutUrl, string? EvisaReference, int? EntriesAllowed, int EntriesUsed, int StayDays, DateTimeOffset? ValidUntil, string? Reason, DateTimeOffset CreatedAt);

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
    DateTimeOffset? ApprovedUntil = null,
    string? Main = null,
    string? SubStatus = null)
{
    /// <summary>ADR-083: not paid yet, so the traveller can change, discard or replace it.</summary>
    public bool IsDraft => Open && SubStatus == "Draft";
}

/// <summary>ADR-051: a member country as published to every home: whether it takes applications and hosts citizens of non-members.</summary>
public sealed record CountryProfileView(string Country, string Participation, string? NationalityCode, bool? AcceptsNonMemberNationals = null, string? FastTrackLanes = null, IReadOnlyList<string>? WithheldDocuments = null, int? ReapplyAfterDays = null, string? TravellerPortalUrl = null, ChosenColours? Colours = null, CountryTitle? Title = null);

/// <summary>ADR-081: the title a country gave its portal in its settings.</summary>
public sealed record CountryTitle(string? En = null, string? Ar = null)
{
    /// <summary>The title as the portal's header shows it; VNTI for a language the country left empty.</summary>
    public static string Of(CountryTitle? title, string language) => (language == "ar" ? title?.Ar : title?.En) is { Length: > 0 } own ? own : "VNTI";
}

