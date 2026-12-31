namespace Vnti.Core.Services.Messaging;

/// <summary>Federation and local message types, versioned by name (ADR-023). Payload records below.</summary>
public static class MessageTypes
{
    public const string SubmissionPackage = "Application.SubmissionPackage.v1";
    public const string StatusChanged = "Application.StatusChanged.v1";
    public const string ApplicantResponse = "Application.ApplicantResponse.v1";
    public const string Withdraw = "Application.Withdraw.v1";

    /// <summary>Home to node (ADR-084): the application the traveller had discarded was paid after all and is open again.</summary>
    public const string Reinstate = "Application.Reinstate.v1";
    public const string ReconsiderationRequest = "Application.ReconsiderationRequest.v1";
    public const string ProductPublished = "Catalogue.ProductPublished.v1";
    public const string CarrierPolicyPublished = "Catalogue.CarrierPolicyPublished.v1";
    public const string DocumentChanged = "Traveller.DocumentChanged.v1";
    public const string RelinkRequest = "Authorisation.RelinkRequest.v1";

    /// <summary>
    /// OP item 19 (ADR-066): requesting node to provider node, directly: a signed request about a person, matched by the
    /// provider on passport number, issuing country and date of birth. Never routed through the traveller's hosting country.
    /// </summary>
    public const string CountryRequest = "CountryRequest.v1";

    /// <summary>Provider node to requesting node: the request arrived; when the provider's response target falls due.</summary>
    public const string CountryRequestAcknowledged = "CountryRequest.Acknowledged.v1";

    /// <summary>O38: provider node to requesting node: the provider asks the requester to clarify before it decides.</summary>
    public const string CountryRequestClarification = "CountryRequest.Clarification.v1";

    /// <summary>O38: requesting node to provider node: the requester's clarification; the request is open again.</summary>
    public const string CountryRequestClarified = "CountryRequest.Clarified.v1";

    /// <summary>O38: requesting node to provider node: the requester withdraws a request that is not answered yet.</summary>
    public const string CountryRequestWithdrawn = "CountryRequest.Withdrawn.v1";

    /// <summary>Provider node to requesting node, directly: the signed answer.</summary>
    public const string DataAccessResponse = "DataAccess.Response.v1";

    /// <summary>Node to home: a verifier or carrier received data about a traveller (FR-AUD-011 disclosure log).</summary>
    public const string DisclosureNotice = "Traveller.DisclosureNotice.v1";

    /// <summary>Node to the traveller's service: a first-time visitor's first entry was recorded (ADR-034).</summary>
    public const string FirstEntryRecorded = "Traveller.FirstEntryRecorded.v1";
    public const string CardIssuanceRequested = "Traveller.CardIssuanceRequested.v1";

    /// <summary>Local only: continue an application's workflow after the triggering transaction commits.</summary>
    public const string WorkflowAdvance = "Workflow.Advance.v1";
    public const string BorderWriteBack = "Border.WriteBack.v1";
    public const string NationalAuthorisationSync = "National.AuthorisationSync.v1";

    /// <summary>Inside a node: ask the country's eVisa system to issue a paid entry right (ADR-074).</summary>
    public const string EntryRightApply = "EntryRight.Apply.v1";

    /// <summary>Local only: send a traveller notification after the triggering transaction commits.</summary>
    public const string NotifyTraveller = "Notification.Traveller.v1";

    /// <summary>Node to home: the country's participation tier, home attestation offer and fast-track lanes (ADR-028).</summary>
    public const string CountryProfile = "Catalogue.CountryProfile.v1";

    /// <summary>Home to node: the traveller changed the employer a destination received (ADR-028).</summary>
    public const string EmployerChanged = "Traveller.EmployerChanged.v1";

    /// <summary>Home to node: the traveller lost a device; cancel every wallet copy and offer a fresh one (ADR-028).</summary>
    public const string WalletReset = "Authorisation.WalletReset.v1";

    /// <summary>Home to destination node: the traveller declared a trip under this application (ADR-041).</summary>
    public const string TripDeclared = "Trip.Declared.v1";

    /// <summary>Home to destination node: the traveller cancelled a trip that was sent for clearance (ADR-098).</summary>
    public const string TripCancelled = "Trip.Cancelled.v1";

    /// <summary>Destination node to home: the pre-travel check's answer.</summary>
    public const string TripCheckResult = "Trip.CheckResult.v1";

    /// <summary>Home to destination node: the traveller asks for an entry right of one type under this application (ADR-074).</summary>
    public const string EntryRightRequested = "EntryRight.Requested.v1";

    /// <summary>Destination node to home: the state of an entry right (payment due, applying, issued, used up, expired).</summary>
    public const string EntryRightStatus = "EntryRight.Status.v1";

    /// <summary>Destination node to the traveller's home: does the record behind this application still stand (consultIssuer)?</summary>
    public const string IssuerConsultationRequest = "Trip.IssuerConsultationRequest.v1";

    /// <summary>Home to destination node: the issuer's answer, a result and reason codes only.</summary>
    public const string IssuerConsultationResult = "Trip.IssuerConsultationResult.v1";

    /// <summary>A country's node to its own home service: what it granted another member, without secrets (ADR-047).</summary>
    public const string CountryGrantChanged = "Integration.CountryGrantChanged.v1";

    /// <summary>A home service to its own country's node: the CSCA trust store changed, so its other administrators are told (ADR-097).</summary>
    public const string TrustStoreChanged = "TrustStore.Changed.v1";

    /// <summary>A home service to its own country's node: the current grant token for another member (ADR-047). Answered at once, never queued.</summary>
    public const string PeerTokenRequest = "Integration.PeerTokenRequest.v1";
}

/// <summary>Purposes carried in every envelope and checked by the receiver (FR-FED purpose binding).</summary>
public static class MessagePurposes
{
    public const string ApplicationProcessing = "application-processing";
    public const string StatusNotification = "status-notification";
    public const string CataloguePublication = "catalogue-publication";
    public const string AuthorisationMaintenance = "authorisation-maintenance";
    public const string TravellerNotification = "traveller-notification";
    public const string CrossBorderDataRequest = "cross-border-data-request";
    public const string DisclosureLog = "disclosure-log";

    /// <summary>ADR-041: a declared trip, its pre-travel check and the issuer consultation it may make.</summary>
    public const string PreTravelCheck = "pre-travel-check";

    /// <summary>ADR-047: which member country may send what, between a country's own node and home service.</summary>
    public const string CountryAccess = "country-access";

    /// <summary>ADR-097: what changed in the country's own CSCA trust store.</summary>
    public const string TrustStoreMaintenance = "trust-store-maintenance";
}

/// <summary>Home service to its own node (ADR-097).</summary>
/// <param name="Change">added: in use at once; waiting: found by a scheduled pull, one person activates them.</param>
/// <param name="Actor">Who did it; the person is not told about their own work.</param>
/// <param name="Issuers">The issuing states of the certificates, three-letter codes.</param>
public sealed record TrustStoreChangedV1(string Change, string Actor, int Certificates, IReadOnlyList<string> Issuers, DateTimeOffset ChangedAt);

/// <summary>Node to its own home service (ADR-047). <paramref name="Revision"/> grows with every change; an older one is ignored.</summary>
public sealed record CountryGrantChangedV1(string MemberCountry, string ClientId, string Status, IReadOnlyList<string> Permissions, IReadOnlyList<string> Networks, int Revision, DateTimeOffset ChangedAt);

/// <param name="Country">The member country the token is for.</param>
/// <param name="RejectedToken">A token that country no longer accepted, so the node asks for a new one.</param>
public sealed record PeerTokenRequestV1(string Country, string? RejectedToken = null);

/// <param name="Token">Null when the node holds no usable token; <paramref name="Problem"/> says why.</param>
public sealed record PeerTokenV1(string? Token, DateTimeOffset? ExpiresAt, string? Problem);

/// <param name="VettingBasis">ADR-030, ADR-034, ADR-061: home, visited, firstVisit or resident; what stands behind the traveller's identity verification.</param>
/// <param name="Verification">ADR-061 decision 4: verified or partiallyVerified (internal, never shown to the traveller); null from a home service older than ADR-061.</param>
/// <param name="Confirmations">ADR-061 decision 5: the member countries whose border confirmed the traveller in person, and when.</param>
/// <param name="Residence">ADR-061 decision 3: for a resident, the residency country and the permit's expiry.</param>
public sealed record ApplicantData(string GivenNames, string Surname, DateOnly DateOfBirth, string Nationality, IReadOnlyList<NameVariantV1>? Names = null, string? VettingBasis = null,
    string? Verification = null, IReadOnlyList<InPersonConfirmationV1>? Confirmations = null, ResidenceV1? Residence = null);

/// <summary>ADR-061 decision 5: "confirmed in person by <paramref name="Country"/> on <paramref name="ConfirmedAt"/>".</summary>
public sealed record InPersonConfirmationV1(string Country, DateTimeOffset ConfirmedAt);

/// <summary>ADR-061 decision 3: a residence permit the residency country's register confirmed (the number stays at the home service).</summary>
public sealed record ResidenceV1(string Country, DateOnly ValidUntil);

/// <summary>A self-declared name variant (FR-ID-005), sent only in the scripts the product asks for.</summary>
public sealed record NameVariantV1(string Script, string Purpose, string GivenNames, string Surname, string? TransliterationScheme);

public sealed record DocumentData(string DocumentType, string IssuingCountry, string Number, DateOnly ExpiresOn, string ChipStatus, ChipEvidenceV1? Chip = null);

/// <summary>Public CSCA trust material from the home service trust store (FR-ID-016): certificate and latest CRL, base64 DER.</summary>
public sealed record ChipTrustAnchorV1(string IssuingCountry, string Thumbprint, string Certificate, string? Crl);

/// <summary>
/// Chip evidence a destination can re-verify against the same trust material (FR-ID-016): the SOD
/// (hashes and Document Signer certificate) and DG1 (MRZ). DG2 itself is not in it; the passport photo travels as a picture (ADR-076).
/// </summary>
public sealed record ChipEvidenceV1(string Sod, string? Dg1, IReadOnlyList<ChipTrustAnchorV1> TrustAnchors);

/// <summary>Evidence summary disclosed to a destination: outcome, confidence and provenance, never a biometric sample or template.</summary>
public sealed record EvidenceSummary(
    string Kind,
    string Outcome,
    decimal? Confidence,
    string Provider,
    DateTimeOffset ObservedAt,
    string? Modality = null,
    string? Method = null,
    decimal? Quality = null,
    string? ProcessingLocation = null,
    int? AssuranceLevel = null,
    string? VettingCountry = null,
    string? VettingBasis = null);

/// <summary>
/// Home to node: one destination application from a multi-destination submission (ADR-021). Carries
/// only the fields the traveller consented to disclose, under the destination's subject id.
/// </summary>
/// <remarks>ADR-037: where the home country seals answers, <c>Answers</c> is empty and <c>SealedAnswers</c> carries them as a JWE only the destination node can open. ADR-076: <c>Photos</c> are the passport photo and the live selfie, when the consent names them.</remarks>
public sealed record SubmissionPackageV1(
    Guid DraftId,
    Guid SubmissionId,
    string SubjectId,
    string ProductCode,
    int ProductVersion,
    bool Expedited,
    ApplicantData Applicant,
    DocumentData Document,
    IReadOnlyList<EvidenceSummary> Evidence,
    IReadOnlyDictionary<string, string> Answers,
    Guid ConsentId,
    IReadOnlyList<string> DisclosedFields,
    FinancialAssertionsV1? Financial = null,
    IReadOnlyList<DocumentData>? SupportingDocuments = null,
    bool Priority = false,
    FirstApprovedV1? FirstApprovedBy = null,
    EmployerV1? Employer = null,
    string? RenewsApplicationNumber = null,
    string? SealedAnswers = null,
    IReadOnlyList<AttachmentV1>? Attachments = null,
    FirstApprovalV1? FirstApproval = null,
    PrepaidV1? Prepaid = null,
    ContactDetailsV1? Contact = null,
    IReadOnlyList<string>? WithheldAttachments = null,
    IReadOnlyList<AttachmentV1>? Photos = null,
    HomeAssessmentV1? HomeAssessment = null,
    string? SealedHomeAssessment = null);

/// <summary>
/// ADR-049: this application is the submission's first approval. It lists the destinations that wait for it and,
/// with a single payment, the fees of those destinations this country collects (each in the destination's currency).
/// </summary>
public sealed record FirstApprovalV1(string Kind, IReadOnlyList<WaitingDestinationV1> Destinations, IReadOnlyList<CollectV1>? Collect = null);

public sealed record WaitingDestinationV1(string Country, string ProductCode);

/// <summary>
/// ADR-049 decision 4: a destination's fee to collect, as that destination quotes it, and the amount the first approver
/// charges for it in its own currency (converted at the rates the first approver publishes).
/// </summary>
public sealed record CollectV1(Guid DraftId, string Destination, string ProductCode, FeeQuote Quote, decimal Charged, string ChargedCurrency);

/// <summary>ADR-049 decision 4: the first approver collected this destination's fee; the destination opens no checkout.</summary>
public sealed record PrepaidV1(string Collector, string Reference, decimal Amount, string Currency);

/// <summary>The traveller's employer or sponsoring organisation (ADR-028), sent only where the product asks for it.</summary>
/// <param name="Status">
/// Ahmad 22 December 2026: the employment status (<see cref="Vnti.Core.Domain.Constants.EmploymentStatuses"/>). Someone
/// employed, self-employed, or a business owner or investor names the company; someone not employed, retired or a student
/// names none (organisation, role and country are empty). Null on records saved before: read as employed.
/// </param>
public sealed record EmployerV1(string Organisation, string Role, string Country, string? RegistrationNumber, string? Status = null);

/// <summary>ADR-051 decision 6: the traveller's postal address and phone, sent only where a service asks for them.</summary>
/// <param name="CityCode">ADR-098: the city's code in the list its country publishes; <paramref name="City"/> is then the list's name. Null: typed.</param>
/// <param name="CityNotListed">ADR-098: the traveller said the city is not in the country's list and typed it.</param>
public sealed record ContactDetailsV1(string AddressLine1, string? AddressLine2, string City, string? Region, string? PostalCode, string Country, string Phone,
    string? CityCode = null, bool CityNotListed = false);

/// <summary>
/// OP item 25 (replaces the home-country attestation of ADR-028): the country that approved this application first,
/// <paramref name="Kind"/> home or primary, and when. Sent only where the destination's service uses it.
/// </summary>
public sealed record FirstApprovedV1(string Country, string Kind, DateTimeOffset ApprovedAt);

/// <summary>
/// Financial assertions derived by VNTI from a financial document or an open-banking connection
/// (FR-FIN-012, 015). A destination receives only the fields its product is authorised to receive;
/// the others are null. The document itself never leaves the vault.
/// </summary>
public sealed record FinancialAssertionsV1(
    string? DocumentClass,
    string? Method,
    bool? SourceVerified,
    string? Currency,
    DateOnly? PeriodStart,
    DateOnly? PeriodEnd,
    decimal? OpeningBalance,
    decimal? ClosingBalance,
    decimal? AverageBalance,
    decimal? MinimumBalance,
    bool? RecurringIncome,
    decimal? MonthlyIncome,
    decimal? MinFieldConfidence,
    IReadOnlyList<string>? Issues,
    DateTimeOffset AnalysedAt)
{
    public FinancialAssertionsV1 Restrict(IReadOnlyCollection<string> allowed)
    {
        bool Has(string field) => allowed.Contains(field, StringComparer.Ordinal);
        return new(
            Has(FinancialAssertionFields.DocumentClass) ? DocumentClass : null,
            Has(FinancialAssertionFields.Method) ? Method : null,
            Has(FinancialAssertionFields.Method) ? SourceVerified : null,
            Has(FinancialAssertionFields.Balances) ? Currency : null,
            Has(FinancialAssertionFields.Period) ? PeriodStart : null,
            Has(FinancialAssertionFields.Period) ? PeriodEnd : null,
            Has(FinancialAssertionFields.Balances) ? OpeningBalance : null,
            Has(FinancialAssertionFields.Balances) ? ClosingBalance : null,
            Has(FinancialAssertionFields.Balances) ? AverageBalance : null,
            Has(FinancialAssertionFields.Balances) ? MinimumBalance : null,
            Has(FinancialAssertionFields.Income) ? RecurringIncome : null,
            Has(FinancialAssertionFields.Income) ? MonthlyIncome : null,
            Has(FinancialAssertionFields.Quality) ? MinFieldConfidence : null,
            Has(FinancialAssertionFields.Quality) ? Issues : null,
            AnalysedAt);
    }
}

/// <summary>Groups of financial assertions a product may be authorised to receive (FR-FIN-015).</summary>
public static class FinancialAssertionFields
{
    public const string DocumentClass = "documentClass";
    public const string Method = "method";
    public const string Period = "period";
    public const string Balances = "balances";
    public const string Income = "income";
    public const string Quality = "quality";

    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal) { DocumentClass, Method, Period, Balances, Income, Quality };
}

/// <summary>One line of a fee quote. Recipient says who the money is for (FR-PAY-008); an exempted line shows the waived amount as zero.</summary>
/// <summary>One quoted line. Account code and tax rate are carried only for lines that are not in the product (ADR-032: the operator's platform fee).</summary>
public sealed record FeeLineQuote(string Code, string Label, decimal Amount, string? Recipient = null, bool Exempted = false, string? AccountCode = null, decimal? TaxRatePercent = null);

public sealed record FeeQuote(string Currency, IReadOnlyList<FeeLineQuote> Lines, decimal Total);

/// <summary>
/// A question to the traveller. O37: a Document activity names the documents to upload with the answer
/// (<paramref name="Documents"/>); an Additional information activity may name a form of the destination's library
/// (<paramref name="Form"/>), filled in with the answer.
/// </summary>
public sealed record InformationRequestView(Guid Id, string Question, DateTimeOffset RespondBy, IReadOnlyList<Catalogue.RequestedDocument>? Documents = null, InformationForm? Form = null);

/// <summary>O37: the form an information request asks the traveller to fill in, with the options of its lists.</summary>
public sealed record InformationForm(string Code, LocalText? Name, Catalogue.FormLayout Layout, string DefaultLanguage, IReadOnlyDictionary<string, IReadOnlyList<LookupOption>>? Lookups = null);

/// <summary>Node to home: the traveller-visible state of one application. Internal findings never travel.</summary>
/// <param name="ReasonLabel">ADR-063 (walkthrough item 13): the label of the decision reason, from the destination's list.</param>
/// <param name="TravellerNote">ADR-063: the officer's optional note to the traveller; the internal note never travels.</param>
/// <param name="SuspendedUntil">ADR-094: the last day of a suspension that has an end.</param>
/// <param name="Reinstated">ADR-094: the authorisation is valid again after a suspension.</param>
/// <param name="HomeAssessment">ADR-095: with a home approval only, for the other countries' officers.</param>
public sealed record StatusChangedV1(
    Guid DraftId,
    string ApplicationNumber,
    string Status,
    string? NextAction,
    FeeQuote? Quote,
    string? CheckoutUrl,
    InformationRequestView? InformationRequest,
    string? ReasonCode,
    string? CredentialJws,
    DateTimeOffset? ValidUntil,
    DateTimeOffset OccurredAt,
    string? WalletOffer = null,
    IReadOnlyList<RenderedNotice>? Notices = null,
    string? WalletTxCode = null,
    string? IdentityCheckUrl = null,
    LocalText? ReasonLabel = null,
    string? TravellerNote = null,
    bool PaidAfterDiscard = false,
    DateOnly? SuspendedUntil = null,
    bool Reinstated = false,
    HomeAssessmentV1? HomeAssessment = null);

/// <summary>
/// ADR-095: what the home country tells the officers of the other countries about its citizen with its approval. The level
/// only: no numbers, matrix or criteria. The traveller never sees it.
/// </summary>
/// <param name="State">level, not-shared (the country does not send it) or not-assessed (it has no level).</param>
/// <param name="Note">The approving officer's optional note to the other countries' officers.</param>
public sealed record HomeAssessmentV1(string Country, string State, string? Level = null, string? Note = null)
{
    public const string Given = "level";
    public const string NotShared = "not-shared";
    public const string NotAssessed = "not-assessed";
}

/// <summary>
/// Node to the traveller's service (ADR-034 decision 5): the destination's border recorded the first entry of a
/// first-time visitor under this application. The service upgrades the traveller's basis when it is that country's.
/// </summary>
public sealed record FirstEntryRecordedV1(Guid DraftId, string Country, DateTimeOffset EnteredAt);

/// <summary>Home to destination node (ADR-041 decision 2): a trip the traveller declared; no booking data beyond this.</summary>
/// <param name="DepartureDate">ADR-063, ADR-097: the day the traveller leaves, as in their own calendar; clearance opens within the destination's window.</param>
/// <param name="Purpose">ADR-063: the purpose code from the destination's purpose lookup, asked per trip, not at pre-clearance.</param>
/// <param name="StayDays">ADR-063: the stay the traveller declares for this trip.</param>
/// <param name="IdentityRechecked">ADR-063: the home service re-checked liveness and face match against the profile for this trip.</param>
/// <param name="Photo">ADR-076: the selfie of that re-check, for the destination's officers.</param>
public sealed record TripDeclaredV1(Guid DraftId, Guid TripId, string Mode, string? Carrier, string? ServiceNumber, DateOnly ArrivalDate,
    DateOnly? DepartureDate = null, string? Purpose = null, int? StayDays = null, bool IdentityRechecked = false, AttachmentV1? Photo = null,
    DateTimeOffset? PassportConfirmedAt = null);

/// <summary>Home to destination node (ADR-098): the traveller is not making this trip.</summary>
public sealed record TripCancelledV1(Guid DraftId, Guid TripId, DateTimeOffset CancelledAt);

/// <summary>Destination node to home (ADR-041 decision 6): clear or actionNeeded, with reason codes. Never a guarantee of entry.</summary>
public sealed record TripCheckResultV1(Guid DraftId, Guid TripId, string Result, IReadOnlyList<string> Reasons, DateTimeOffset CheckedAt);

/// <summary>Destination node to the traveller's home (ADR-041 decision 4): re-confirm the record behind this application for a trip on this date.</summary>
public sealed record IssuerConsultationRequestV1(Guid DraftId, Guid ConsultationId, DateOnly ArrivalDate);

/// <summary>Home to destination node: passed, review or failed, with reason codes only; no personal data.</summary>
public sealed record IssuerConsultationResultV1(Guid DraftId, Guid ConsultationId, string Result, IReadOnlyList<string> Reasons, DateTimeOffset AnsweredAt);

/// <summary>Answers and reason codes of a pre-travel check (ADR-041). The portal and app translate the codes.</summary>
public static class TripChecks
{
    public const string Clear = "clear";
    public const string ActionNeeded = "actionNeeded";

    public const string NotAuthorised = "not-authorised";

    /// <summary>ADR-093, ADR-094: the approval the trip was cleared under is suspended or was revoked.</summary>
    public const string ApprovalSuspended = "approval-suspended";
    public const string ApprovalRevoked = "approval-revoked";

    /// <summary>ADR-093: the country's own system reports unpaid fines; the traveller pays them there, not in VNTI.</summary>
    public const string FinesUnpaid = "fines-unpaid";

    /// <summary>ADR-093: there is no valid approval on the arrival day; an officer cannot change that by clearing the trip, so it is answered at once.</summary>
    public static bool WithoutApproval(string reason) => reason is NotAuthorised or RequiresRelink or NotYetValid or ExpiresBeforeArrival or EntriesUsed or ApprovalSuspended or ApprovalRevoked or DocumentReplaced;

    /// <summary>The trip lost its clearance because the approval changed; the traveller is told about the approval, not twice.</summary>
    public static bool FollowsApproval(string reason) => reason is ApprovalSuspended or ApprovalRevoked or DocumentReplaced;
    public const string RequiresRelink = "requires-relink";
    public const string NotYetValid = "not-yet-valid";
    public const string ExpiresBeforeArrival = "expires-before-arrival";
    public const string EntriesUsed = "entries-used";

    /// <summary>ADR-063: the declared stay is longer than the authorisation allows.</summary>
    public const string StayTooLong = "stay-too-long";

    /// <summary>ADR-063: an officer looked at the trip and asks the traveller to act (auto-clear off).</summary>
    public const string OfficerRefused = "officer-action-needed";
    public const string ProfileNotActive = "profile-not-active";
    public const string DocumentReplaced = "document-replaced";
    public const string DocumentExpired = "document-expired";
    public const string IdentityEvidenceExpired = "identity-evidence-expired";
    public const string CardCancelled = "card-cancelled";
    public const string IssuerUnavailable = "issuer-unavailable";
    public const string IssuerFailed = "issuer-failed";
    public const string IssuerReview = "issuer-review";
    public const string AssessmentNotSatisfied = "assessment-not-satisfied";
    public const string CheckNotPassed = "check-not-passed";
    public const string CheckUnavailable = "check-unavailable";

    /// <summary>ADR-087, home side only: the trip waits for its entry right.</summary>
    public const string WaitingEntryRight = "waitingEntryRight";

    /// <summary>ADR-087, home side only: the destination did not issue the entry right, so the trip was not sent.</summary>
    public const string EntryRightRefused = "entry-right-refused";

    /// <summary>ADR-087, home side only: the departure passed before the entry right was issued.</summary>
    public const string EntryRightLate = "entry-right-late";
}

/// <summary>
/// The destination's own notification text for a status change, one per language and channel it has
/// templates for (FR-NOT-002). The home picks the traveller's language and never edits the text.
/// </summary>
public sealed record RenderedNotice(string Language, string Channel, string Subject, string Body, int TemplateVersion);

/// <summary>
/// Home to node, through the traveller's browser and signed with the home service federation key: the signed-in traveller
/// approved a wallet's authorisation request (ADR-027 decision 3). The node checks the state it sent.
/// </summary>
public sealed record WalletSignInV1(string SubjectId, string State, Guid? DraftId, DateTimeOffset IssuedAt);

/// <summary>
/// Home to node: the traveller's answer. O37: with the form's answers and the requested documents (each file's
/// <see cref="AttachmentV1.Code"/> is the requested document's position, "rfi-1", "rfi-2", ...).
/// </summary>
public sealed record ApplicantResponseV1(Guid DraftId, Guid InformationRequestId, string Response, IReadOnlyDictionary<string, string>? Answers = null, IReadOnlyList<AttachmentV1>? Attachments = null);

/// <param name="Discarded">ADR-083: the traveller discarded or replaced the application before paying it.</param>
/// <param name="Replaced">ADR-084: it was paid, but the traveller has another application, so it is closed all the same.</param>
public sealed record WithdrawV1(Guid DraftId, string Reason, bool Discarded = false, bool Replaced = false);

/// <summary>ADR-084: home to node, the answer to <see cref="StatusChangedV1.PaidAfterDiscard"/> when the traveller has no other application.</summary>
public sealed record ReinstateV1(Guid DraftId);

/// <summary>Home to node: the traveller asks the destination to reconsider a refusal (FR-APP-014).</summary>
public sealed record ReconsiderationRequestV1(Guid DraftId, string Grounds);

/// <summary>
/// One fee line of a product (FR-PAY-002, 008, 009). Recipient is the government (default) or the
/// platform operator; the account code is the treasury or ledger code the line settles to; the tax rate
/// is the share of the amount that is tax, included in the amount; nationalities listed are exempt.
/// </summary>
public sealed record FeeLineDefinition(
    string Code,
    string Label,
    decimal Amount,
    string AppliesWhen,
    string? Recipient = null,
    string? AccountCode = null,
    decimal? TaxRatePercent = null,
    IReadOnlyList<string>? ExemptNationalities = null,
    LocalText? Labels = null,
    LocalText? Description = null)
{
    /// <summary>The label in <paramref name="language"/> where translated; otherwise <see cref="Label"/>.</summary>
    public string LabelFor(string? language) => language is not null && Labels?.TryGetValue(language, out var l) == true && !string.IsNullOrWhiteSpace(l) ? l : Label;
}

public static class FeeRecipients
{
    public const string Government = "government";
    public const string Platform = "platform";

    public static string Of(string? recipient) => recipient ?? Government;
}

/// <summary>
/// ADR-074: an entry right a destination sells at trip time to the nationalities that need one (a visa issued by the
/// destination's own eVisa system). The fee is in the service's currency and goes to the government. Entries null means
/// unlimited; ValidDays null means until the pre-clearance (card) expires.
/// </summary>
public sealed record EntryTypeDefinition(
    string Code,
    LocalText Label,
    IReadOnlyList<string> Nationalities,
    decimal Fee,
    int? Entries = null,
    int StayDays = 30,
    int? ValidDays = null,
    LocalText? Description = null)
{
    public const int MaxTypes = 10;

    public bool AppliesTo(string? nationality) => nationality is not null && Nationalities.Contains(nationality, StringComparer.Ordinal);

    /// <summary>The entry types offered to a nationality; empty when it needs none.</summary>
    public static IReadOnlyList<EntryTypeDefinition> For(IReadOnlyList<EntryTypeDefinition>? types, string? nationality) =>
        (types ?? []).Where(t => t.AppliesTo(nationality)).ToList();

    /// <summary>The last moment the right can be used: the type's own days from issue, never past the pre-clearance.</summary>
    public DateTimeOffset ValidUntil(DateTimeOffset issuedAt, DateTimeOffset? preclearanceUntil)
    {
        var own = ValidDays is { } days ? issuedAt.AddDays(days) : preclearanceUntil ?? issuedAt.AddDays(365);
        return preclearanceUntil is { } until && until < own ? until : own;
    }

    public static IReadOnlyList<string> Validate(IReadOnlyList<EntryTypeDefinition>? types, string defaultLanguage)
    {
        var problems = new List<string>();
        if (types is null)
        {
            return problems;
        }

        if (types.Count > MaxTypes)
        {
            problems.Add($"at most {MaxTypes} entry types");
        }

        foreach (var type in types)
        {
            var code = type.Code ?? string.Empty;
            if (!System.Text.RegularExpressions.Regex.IsMatch(code, "^[a-z][a-z0-9-]{0,39}$"))
            {
                problems.Add($"entry type code '{code}' must be lower-case letters, digits or '-' (up to 40)");
            }

            if (type.Label is null || !type.Label.TryGetValue(defaultLanguage, out var label) || string.IsNullOrWhiteSpace(label))
            {
                problems.Add($"entry type '{code}' needs a label in {defaultLanguage}");
            }

            if (type.Nationalities is null || type.Nationalities.Count == 0 || type.Nationalities.Any(n => n is null || !System.Text.RegularExpressions.Regex.IsMatch(n, "^[A-Z]{3}$")))
            {
                problems.Add($"entry type '{code}' needs one or more nationalities as ICAO three-letter codes");
            }

            if (type.Fee < 0)
            {
                problems.Add($"entry type '{code}' has a negative fee");
            }

            if (type.Entries is { } entries && entries is < 1 or > 99)
            {
                problems.Add($"entry type '{code}' allows 1 to 99 entries, or leave it empty for unlimited");
            }

            if (type.StayDays is < 1 or > 365)
            {
                problems.Add($"entry type '{code}' stay is 1 to 365 days");
            }

            if (type.ValidDays is { } valid && valid is < 1 or > 3650)
            {
                problems.Add($"entry type '{code}' is valid 1 to 3650 days, or leave it empty for the pre-clearance's validity");
            }
        }

        foreach (var duplicate in types.GroupBy(t => t.Code).Where(g => g.Count() > 1))
        {
            problems.Add($"entry type code '{duplicate.Key}' is used twice");
        }

        return problems;
    }
}

/// <summary>Entry right states (ADR-074), the same on the node and in the home service's copy.</summary>
public static class EntryRightStatuses
{
    /// <summary>Home side only: asked, the destination has not answered yet.</summary>
    public const string Requested = "requested";
    public const string PaymentRequired = "payment-required";
    public const string Applying = "applying";
    public const string Issued = "issued";
    public const string Refused = "refused";
    public const string UsedUp = "used-up";
    public const string Expired = "expired";

    /// <summary>States of a request that is not decided yet; a trip that needs the same type joins it (ADR-087).</summary>
    public static readonly string[] UnderWay = [Requested, PaymentRequired, Applying];
}

/// <summary>Home to destination node (ADR-074).</summary>
public sealed record EntryRightRequestedV1(Guid DraftId, Guid EntryRightId, string TypeCode);

/// <summary>Destination node to home (ADR-074): the whole state, so the latest message wins.</summary>
public sealed record EntryRightStatusV1(
    Guid DraftId,
    Guid EntryRightId,
    string TypeCode,
    string Status,
    string? Number,
    FeeQuote? Quote,
    string? CheckoutUrl,
    string? EvisaReference,
    int? EntriesAllowed,
    int EntriesUsed,
    int StayDays,
    DateTimeOffset? ValidUntil,
    string? Reason,
    DateTimeOffset At);

/// <summary>The public part of a product version, mirrored in the home catalogue.</summary>
public sealed record ProductPublication(
    string Description,
    string Currency,
    IReadOnlyList<FeeLineDefinition> Fees,
    IReadOnlyList<QuestionDefinition> Questions,
    int ValidityDays,
    int MaxStayDays,
    bool ExpediteAvailable,
    int? ReconsiderationDays = null,
    string? FinancialEvidence = null,
    IReadOnlyList<string>? FinancialAssertions = null,
    IdentityRequirements? Identity = null,
    ProcessingTargets? Targets = null,
    string? FirstApproval = null,
    ProductBenefits? Benefits = null,
    IReadOnlyList<string>? TravelDocuments = null,
    string? NationalAuthorisation = null,
    string? Kind = null,
    ServiceContent? Content = null,
    IReadOnlyList<AttachmentRequirement>? Attachments = null,
    int? MaxEntries = null,
    PlatformFeeSnapshot? PlatformFee = null,
    string? DefaultLanguage = null,
    IReadOnlyDictionary<string, IReadOnlyList<LookupOption>>? Lookups = null,
    IReadOnlyList<Catalogue.ApplicantForm>? Forms = null,
    bool? PaymentRequired = null,
    IReadOnlyList<EntryTypeDefinition>? EntryTypes = null)
{
    private string Language => string.IsNullOrWhiteSpace(DefaultLanguage) ? ContentLanguages.Default : DefaultLanguage;

    /// <summary>ADR-059: false when adding this country to an application costs nothing.</summary>
    public bool TakesPayment => PaymentRequired != false;

    /// <summary>ADR-059: the form an applicant of this nationality fills in, or null.</summary>
    public Catalogue.ApplicantForm? FormFor(string? nationality) => Catalogue.ApplicantForms.For(Forms, nationality);

    /// <summary>ADR-059: the service's questions and the fields of the applicant's form.</summary>
    public IReadOnlyList<QuestionDefinition> QuestionsFor(string? nationality) => Catalogue.ApplicantForms.QuestionsFor(Questions, Forms, nationality, Language);

    /// <summary>The travel documents the product accepts (ADR-033 R1); the passport when the product names none.</summary>
    public IReadOnlyList<string> AcceptedTravelDocuments => TravelDocuments is { Count: > 0 } ? TravelDocuments : [Vnti.Core.Services.Identity.DocumentTypes.Passport];

    /// <summary>True when a grant gives lane entitlement only, with no visa effect (ADR-033 R4).</summary>
    public bool IsLaneEnrolment => Kind == ProductKinds.LaneEnrolment;

    /// <summary>True when a grant is registered in the destination's national ETA or eVisa system (ADR-033 R2).</summary>
    public bool IsNationallyLinked => NationalAuthorisation == NationalAuthorisationModes.Linked;

    /// <summary>
    /// Problems in what a traveller's browser renders (ADR-040): a home service checks another country's publication
    /// again before mirroring it, so a faulty or hostile publisher cannot reach travellers with unsafe content.
    /// </summary>
    public IReadOnlyList<string> ContentProblems()
    {
        var language = string.IsNullOrWhiteSpace(DefaultLanguage) ? ContentLanguages.Default : DefaultLanguage;
        return (Content?.Validate(language) ?? []).Concat((Attachments ?? []).SelectMany(a => a.Validate(language)))
            .Concat(Lookup.Validate(Questions, Lookups, language))
            .Concat(Catalogue.ApplicantForms.Validate(Forms, Questions, Lookups, language, resolved: true)).ToList();
    }
}

/// <summary>What a grant of the product is (ADR-033 R4).</summary>
public static class ProductKinds
{
    public const string Authorisation = "authorisation";
    public const string LaneEnrolment = "laneEnrolment";

    /// <summary>ADR-049: the traveller's own country approves the submission before any destination receives it.</summary>
    public const string HomeApproval = "homeApproval";
}

/// <summary>Whether a grant is registered in the destination's national ETA or eVisa system (ADR-033 R2).</summary>
public static class NationalAuthorisationModes
{
    public const string None = "none";
    public const string Linked = "linked";
}

/// <summary>Facilitation a product grants beyond permission to travel (ADR-028). Admission stays the border's decision.</summary>
public sealed record ProductBenefits(bool FastTrackLanes = false);

/// <summary>
/// OP item 25: how a destination's service uses the first approval by the traveller's home or primary country: ignored
/// (not sent), used if present, or required (the application must come after another country's approval).
/// </summary>
public static class FirstApprovalModes
{
    public const string None = "none";
    public const string Accepted = "accepted";
    public const string Required = "required";

    public static bool Uses(string? mode) => mode is Accepted or Required;
}

/// <summary>
/// What a product asks of the traveller's identity beyond the travel document (FR-ID-005, FR-ID-006):
/// name variants in given scripts and supporting documents by type. Sent only when listed here.
/// </summary>
public sealed record IdentityRequirements(
    IReadOnlyList<string>? NameScripts = null,
    bool NameScriptsRequired = false,
    IReadOnlyList<string>? SupportingDocuments = null,
    bool SupportingDocumentsRequired = false,
    bool Employer = false,
    bool EmployerRequired = false,
    bool Address = false,
    bool AddressRequired = false);

/// <summary>
/// A question the destination asks (FR-CAT). Kinds: text, number, date, choice. A choice question takes one code from the
/// product's lookup named by <paramref name="Lookup"/>. <paramref name="Labels"/> and <paramref name="Hint"/> translate the
/// label (ADR-042); <paramref name="Label"/> stays the default-language text.
/// </summary>
public sealed record QuestionDefinition(string Id, string Label, string Kind, bool Required, LocalText? Labels = null, LocalText? Hint = null, string? Lookup = null)
{
    public const string Text = "text";
    public const string Number = "number";
    public const string Date = "date";
    public const string Choice = "choice";

    public static readonly IReadOnlyList<string> Kinds = [Text, Number, Date, Choice];

    public string LabelFor(string? language) => language is not null && Labels?.TryGetValue(language, out var l) == true && !string.IsNullOrWhiteSpace(l) ? l : Label;
}

/// <summary>One entry of a lookup (ADR-042): a stable code the answer carries and its label per language.</summary>
public sealed record LookupOption(string Code, LocalText Label);

/// <remarks>ADR-045: <paramref name="Withdrawn"/> true means the destination stopped offering the product; the home hides it.</remarks>
public sealed record ProductPublishedV1(string Destination, string ProductCode, int Version, string Name, ProductPublication Publication, DateTimeOffset PublishedAt, bool Withdrawn = false);

/// <summary>Home to node: the traveller's document was replaced; authorisations bound to the old one need re-link.</summary>
public sealed record DocumentChangedV1(string SubjectId, DateTimeOffset OccurredAt);

/// <summary>Home to node: the traveller consents to bind an authorisation to a new document.</summary>
public sealed record RelinkRequestV1(Guid DraftId, string SubjectId, DocumentData Document, IReadOnlyList<EvidenceSummary> Evidence, Guid ConsentId);

public sealed record WorkflowAdvanceV1(Guid ApplicationId);

public sealed record BorderWriteBackV1(Guid AuthorisationId);

/// <summary>Local message: register a linked authorisation in the national ETA or eVisa system (ADR-033 R2).</summary>
public sealed record NationalAuthorisationSyncV1(Guid AuthorisationId);

public sealed record EntryRightApplyV1(Guid EntryRightId);

/// <summary>
/// Data a country may ask another country for (FR-FED-003). Only case-level history held by the source
/// node: never biometric templates, financial documents or full national records (FR-FED-007).
/// </summary>
public static class DataAccessScopes
{
    public const string ApplicationHistory = "application-history";
    public const string DecisionHistory = "decision-history";
    public const string AuthorisationStatus = "authorisation-status";

    /// <summary>A signed movement compliance summary of the source country only (FR-MOV-013..015).</summary>
    public const string MovementCompliance = "movement-compliance";

    /// <summary>OP item 16: movement compliance is withdrawn; its code stays only so an old request reads.</summary>
    public static readonly IReadOnlyList<string> All = [ApplicationHistory, DecisionHistory, AuthorisationStatus];
}

public static class DataAccessOutcomes
{
    public const string Released = "Released";
    public const string Refused = "Refused";

    /// <summary>Set by the home when it cannot route the request; the source country never saw it. Old requests only.</summary>
    public const string Undeliverable = "Undeliverable";

    /// <summary>OP item 19: the provider holds no record matching the person's documents and date of birth.</summary>
    public const string NoRecord = "NoRecord";
}

/// <summary>
/// OP item 19: requesting node to provider node. Everything about the person travels inside the signed request
/// (<see cref="CountryRequestBody"/>, a JWS by the requesting node for the provider node).
/// </summary>
public sealed record CountryRequestV1(Guid RequestId, string Attestation);

/// <summary>A travel document the requester holds for the person: the current one first, then earlier ones.</summary>
public sealed record CountryRequestDocument(string Number, string IssuingCountry);

/// <summary>The signed content of a country request.</summary>
public sealed record CountryRequestBody(
    Guid RequestId,
    string RequesterCountry,
    string ProviderCountry,
    string ApplicationNumber,
    IReadOnlyList<CountryRequestDocument> Documents,
    DateOnly DateOfBirth,
    string Purpose,
    string LegalBasis,
    IReadOnlyList<string> Scope,
    string? ExtraRequested,
    string RequestedBy,
    DateTimeOffset RequestedAt);

/// <summary>OP item 18: the provider's response target for this request, so both sides flag it when overdue.</summary>
public sealed record CountryRequestAcknowledgedV1(Guid RequestId, DateTimeOffset DueAt);

/// <summary>O38: the provider's question about a request (text only, at most 2,000 characters).</summary>
public sealed record CountryRequestClarificationV1(Guid RequestId, string Question, DateTimeOffset AskedAt);

/// <summary>O38: the requester's clarification; the provider's response target starts again from its arrival.</summary>
public sealed record CountryRequestClarifiedV1(Guid RequestId, string Answer, DateTimeOffset AnsweredAt);

/// <summary>O38: the requester withdraws the request before it is answered.</summary>
public sealed record CountryRequestWithdrawnV1(Guid RequestId, string Reason, DateTimeOffset WithdrawnAt);

/// <summary>
/// The source country's answer. Attestation is a JWS signed by the source node's federation key and
/// addressed to the requesting node, so the home relays it but cannot alter it (FR-FED-005).
/// </summary>
/// <summary>
/// Node to home: one disclosure to a verifier or carrier (FR-AUD-011). Carries the destination's subject id,
/// never document data. WithheldLegalBasis is set when the destination's law requires the entry to be
/// withheld from the traveller; the home service then records it with that basis and does not show it.
/// </summary>
public sealed record DisclosureNoticeV1(string SubjectId, string RecipientKind, string Recipient, string Purpose, IReadOnlyList<string> Fields, DateTimeOffset OccurredAt, string? WithheldLegalBasis);

public static class DisclosureRecipients
{
    public const string Destination = "Destination";
    public const string Country = "Country";
    public const string Verifier = "Verifier";
    public const string Carrier = "Carrier";
}

public sealed record DataAccessResponseV1(Guid RequestId, string Outcome, string? Attestation, string? Note, DateTimeOffset RespondedAt);

/// <summary>Notification content carries no personal data beyond what the recipient already holds.</summary>
public sealed record NotifyTravellerV1(Guid AccountId, string Subject, string Body);

/// <summary>Deployment ids used as outbox recipients; identical to the federation protocol's ids (ADR-023).</summary>
/// <summary>
/// Deployment identifiers (ADR-031). Each participating country runs a node (destination: applications, decisions,
/// credentials) and a traveller service, "home" (accounts and profiles of its nationals and of non-member nationals
/// it vets). There is no home: nodes and home services address each other directly.
/// </summary>
public static class Deployments
{
    public static string Node(string countryCode) => $"node:{countryCode.ToUpperInvariant()}";

    public static string Home(string countryCode) => $"home:{countryCode.ToUpperInvariant()}";

    public static bool IsNode(string deploymentId) => deploymentId.StartsWith("node:", StringComparison.Ordinal);

    public static bool IsHome(string deploymentId) => deploymentId.StartsWith("home:", StringComparison.Ordinal);

    public static string? CountryOf(string deploymentId) => IsNode(deploymentId) || IsHome(deploymentId) ? deploymentId[5..] : null;
}

/// <summary>
/// Decision targets in hours from payment to decision, per processing tier (FR-PAY-014). A target is a
/// service level for the destination's staff; it never changes the rules or the outcome.
/// </summary>
public sealed record ProcessingTargets(int? StandardHours, int? ExpeditedHours)
{
    public int? For(bool expedited) => expedited ? ExpeditedHours : StandardHours;
}

/// <summary>A destination's carrier check service level and fallback (FR-CRE-012), public by design.</summary>
public sealed record CarrierPolicyV1(string Destination, int Version, decimal AvailabilityTargetPercent, string Fallback, string Instructions, string Contact, DateTimeOffset PublishedAt);

/// <summary>A country's place in the programme (ADR-028): it takes applications, or honours fast-track lanes only.</summary>
public static class ParticipationTiers
{
    public const string Full = "full";
    public const string LanesOnly = "lanesOnly";

    public static bool IsKnown(string? tier) => tier is Full or LanesOnly;
}

/// <summary>
/// Node to home: the country profile, public by design. Only that country's node may publish it. The
/// nationality code is the ICAO code on the country's passports, so the home service can find a citizen's home node.
/// </summary>
/// <param name="AcceptsNonMemberNationals">ADR-049: the country can be the primary (first approving) country for citizens of non-members.</param>
/// <param name="Currency">The currency of this country's fees. The payment mode and exchange rates were removed (22 December 2026): each country collects its own fee.</param>
/// <param name="ReapplyAfterDays">ADR-051 decision 3: days after a refusal before the country can be asked again in an amendment.</param>
/// <param name="TravellerPortalUrl">ADR-051 decision 1: the country's traveller portal, where its citizens and the non-member citizens it hosts sign up.</param>
/// <param name="AcceptsPartiallyVerified">ADR-061 decision 6: the country takes applications from travellers not yet confirmed in person.</param>
/// <param name="TrustsOtherConfirmations">ADR-061 decision 6: another member's in-person confirmation counts here (false: only its own border's).</param>
/// <param name="MinimumAge">ADR-063: the youngest age at which the country takes an application.</param>
/// <param name="MinimumPassportValidityMonths">ADR-063: months the passport must still be valid when the application is made.</param>
/// <param name="ChipPassportRequired">ADR-063: only a passport whose chip VNTI verified is accepted.</param>
/// <param name="ClearanceWindowHours">ADR-063: how many hours before departure trip clearance opens.</param>
/// <param name="WithheldDocuments">ADR-063 (walkthrough item 12): as the hosting country, document types it does not send to a destination, as "CC:type".</param>
/// <param name="Colours">Ahmad 24 December 2026: the country's own portal colours, so its traveller pages match its officer portal.</param>
/// <param name="Cities">ADR-098: the active items of the country's lookup "cities"; empty when it keeps none, and an address there has a typed city.</param>
/// <param name="Title">ADR-081: the name the country gave its portal, shown on its traveller pages and in the app.</param>
public sealed record CountryProfileV1(string Country, string Participation, string? NationalityCode, string? FastTrackLanes, DateTimeOffset PublishedAt, IReadOnlyList<string>? LaneRecognition = null,
    bool AcceptsNonMemberNationals = true, string? Currency = null,
    int ReapplyAfterDays = 0, string? TravellerPortalUrl = null, bool AcceptsPartiallyVerified = true, bool TrustsOtherConfirmations = true,
    int MinimumAge = 18, int MinimumPassportValidityMonths = 6, bool ChipPassportRequired = false, int ClearanceWindowHours = 168,
    IReadOnlyList<string>? WithheldDocuments = null, CountryColoursV1? Colours = null, CountryTitleV1? Title = null, IReadOnlyList<CityV1>? Cities = null);

/// <summary>ADR-098: one city of the list a country keeps in its lookup library, for the address form.</summary>
public sealed record CityV1(string Code, LocalText Name);

/// <summary>The colours a country set in its settings, each #rrggbb or null; the portals use its flag colours for a missing one.</summary>
public sealed record CountryColoursV1(string? Primary, string? Accent, string? Sidebar);

/// <summary>The title of a country's portal from its settings, in English and Arabic; a missing one shows as VNTI.</summary>
public sealed record CountryTitleV1(string? En, string? Ar);

/// <summary>Home to node: the employer the destination holds for an application changed (null: removed).</summary>
public sealed record EmployerChangedV1(Guid DraftId, string SubjectId, EmployerV1? Employer, Guid ConsentId, DateTimeOffset OccurredAt);

/// <summary>Home to node: retire every wallet copy of the authorisation of this application and offer a new one.</summary>
public sealed record WalletResetV1(Guid DraftId, string SubjectId, DateTimeOffset OccurredAt);

/// <summary>ADR-035: a destination's workflow asks the traveller's home service to put this grant on the card.</summary>
public sealed record CardIssuanceRequestedV1(Guid DraftId, string Destination, string AuthorisationNumber, DateTimeOffset ValidUntil);

/// <summary>Checks of questions and lookups shared by the node (publication) and the home (mirror, answers). ADR-042.</summary>
public static class Lookup
{
    public const int MaxLookups = 30;
    public const int MaxOptions = 300;

    public static IEnumerable<string> Validate(IReadOnlyList<QuestionDefinition> questions, IReadOnlyDictionary<string, IReadOnlyList<LookupOption>>? lookups, string defaultLanguage)
    {
        lookups ??= new Dictionary<string, IReadOnlyList<LookupOption>>();
        if (lookups.Count > MaxLookups)
        {
            yield return $"at most {MaxLookups} lookups";
        }

        foreach (var (name, options) in lookups)
        {
            if (!IsCode(name))
            {
                yield return $"lookup '{name}': name must be 1 to 40 lowercase letters, digits or '-'";
            }

            if (options is null || options.Count is 0 or > MaxOptions)
            {
                yield return $"lookup '{name}': 1 to {MaxOptions} options";
                continue;
            }

            if (options.Select(o => o.Code).Distinct(StringComparer.Ordinal).Count() != options.Count)
            {
                yield return $"lookup '{name}': option codes must be unique";
            }

            foreach (var option in options)
            {
                if (string.IsNullOrWhiteSpace(option.Code) || option.Code.Length > 40 || !option.Code.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
                {
                    yield return $"lookup '{name}': option code '{option.Code}' must be 1 to 40 letters, digits, '-' or '_'";
                }

                foreach (var problem in option.Label?.Validate($"lookup '{name}' option '{option.Code}'", defaultLanguage, 200) ?? [$"lookup '{name}' option '{option.Code}': label required"])
                {
                    yield return problem;
                }
            }
        }

        foreach (var question in questions)
        {
            if (!QuestionDefinition.Kinds.Contains(question.Kind))
            {
                yield return $"question '{question.Id}' has unknown kind '{question.Kind}'";
            }

            if (question.Kind == QuestionDefinition.Choice && (question.Lookup is null || !lookups.ContainsKey(question.Lookup)))
            {
                yield return $"question '{question.Id}': a choice question names one of the product's lookups";
            }

            if (question.Kind != QuestionDefinition.Choice && question.Lookup is not null)
            {
                yield return $"question '{question.Id}': only a choice question takes a lookup";
            }

            foreach (var problem in (question.Labels?.Validate($"question '{question.Id}' labels", defaultLanguage, 200) ?? []).Concat(question.Hint?.Validate($"question '{question.Id}' hint", defaultLanguage, 500) ?? []))
            {
                yield return problem;
            }
        }
    }

    /// <summary>The first answer that is not one of its lookup's codes, or null.</summary>
    public static string? InvalidChoice(IReadOnlyList<QuestionDefinition> questions, IReadOnlyDictionary<string, IReadOnlyList<LookupOption>>? lookups, IReadOnlyDictionary<string, string> answers)
    {
        foreach (var question in questions.Where(q => q.Kind == QuestionDefinition.Choice))
        {
            if (answers.TryGetValue(question.Id, out var answer) && !string.IsNullOrWhiteSpace(answer)
                && !(lookups?.GetValueOrDefault(question.Lookup ?? string.Empty)?.Any(o => o.Code == answer.Trim()) ?? false))
            {
                return question.Label;
            }
        }

        return null;
    }

    private static bool IsCode(string name) =>
        name is { Length: >= 1 and <= 40 } && char.IsAsciiLetterLower(name[0]) && name.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-');

    /// <summary>ADR-072: a lookup code of the country's library is a service lookup name.</summary>
    public static bool IsLookupCode(string? code) => code is not null && IsCode(code);

    public static bool IsItemCode(string? code) => code is { Length: >= 1 and <= 40 } && code.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    /// <summary>ADR-072: the checks of a library lookup's name.</summary>
    public static IEnumerable<string> NameProblems(string code, LocalText? name, string defaultLanguage)
    {
        if (!IsCode(code))
        {
            yield return $"lookup '{code}': code must be 1 to 40 lowercase letters, digits or '-', starting with a letter";
        }

        foreach (var problem in name?.Validate($"lookup '{code}' name", defaultLanguage, 100) ?? [$"lookup '{code}': name required"])
        {
            yield return problem;
        }
    }

    /// <summary>ADR-072: the checks of a library item; the same rules a service's own option follows.</summary>
    public static IEnumerable<string> ItemProblems(string lookup, string code, LocalText? label, string defaultLanguage)
    {
        if (!IsItemCode(code))
        {
            yield return $"lookup '{lookup}': option code '{code}' must be 1 to 40 letters, digits, '-' or '_'";
        }

        foreach (var problem in label?.Validate($"lookup '{lookup}' option '{code}'", defaultLanguage, 200) ?? [$"lookup '{lookup}' option '{code}': label required"])
        {
            yield return problem;
        }
    }

    /// <summary>
    /// ADR-072: the lookups a definition carries once submitted. Every lookup the definition names (its own lookups, its
    /// choice questions, the list controls of its forms, and <paramref name="alwaysNamed"/>) is taken from the library
    /// when the library has it with at least one active item; otherwise the definition's own copy is kept.
    /// </summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<LookupOption>>? Resolve(
        IReadOnlyDictionary<string, IReadOnlyList<LookupOption>>? own,
        IEnumerable<string?> named,
        IReadOnlyDictionary<string, IReadOnlyList<LookupOption>> library,
        params string[] alwaysNamed)
    {
        var names = (own?.Keys ?? []).Concat(named.Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n!)).Concat(alwaysNamed).Distinct(StringComparer.Ordinal);
        var result = new Dictionary<string, IReadOnlyList<LookupOption>>(StringComparer.Ordinal);
        foreach (var name in names)
        {
            if (library.TryGetValue(name, out var options) && options.Count > 0)
            {
                result[name] = options;
            }
            else if (own?.TryGetValue(name, out var mine) == true)
            {
                result[name] = mine;
            }
        }

        return result.Count == 0 && own is null ? null : result;
    }
}
