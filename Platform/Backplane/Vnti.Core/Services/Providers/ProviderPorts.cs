using Vnti.Core.Services.Messaging;
using Vnti.Core.Services.Assessments;

namespace Vnti.Core.Services.Providers;

// Ports to external providers (SRS 13). The pilot binds every port to the simulators; production
// binds certified providers. Results keep provenance (provider, reference) for evidence records.

public sealed record ScreeningRequest(string SubjectRef, string GivenNames, string Surname, DateOnly DateOfBirth, string Nationality);

public enum ScreeningSourceKind
{
    /// <summary>Official sanctions lists, national watchlists, law-enforcement sources.</summary>
    Official,

    /// <summary>Approved commercial PEP and adverse-media data: supplemental only (FR-SEC-005).</summary>
    Commercial,
}

/// <summary>One source consulted by a screening run, with the list version it used (FR-SEC-004).</summary>
public sealed record ScreeningSourceStatus(string Source, ScreeningSourceKind Kind, string? ListVersion, bool Available);

/// <summary>One candidate record returned by a source. MatchType is "match" or "possibleMatch".</summary>
public sealed record ScreeningHitData(string Source, ScreeningSourceKind SourceKind, string ListVersion, string MatchType, decimal Confidence, string MatchAttributes);

public sealed record ScreeningOutcome(CheckResult Result, IReadOnlyList<ScreeningSourceStatus> Sources, IReadOnlyList<ScreeningHitData> Hits);

/// <summary>Sanctions and watchlist screening inside the destination node (SRS v1.2 business activity, FR-SEC-009).</summary>
public interface IScreeningProvider
{
    Task<ScreeningOutcome> ScreenAsync(ScreeningRequest request, CancellationToken cancellationToken);
}

public sealed record DocumentCheckRequest(string IssuingCountry, string DocumentType, string DocumentNumber);

/// <summary>Stolen and lost travel document check, routed through the destination's NCB (SRS v1.2).</summary>
public interface ISltdProvider
{
    Task<CheckResult> CheckAsync(DocumentCheckRequest request, CancellationToken cancellationToken);
}

/// <summary>
/// What the national border system receives about an authorisation (FR-INT-002): enough to match the
/// traveller's document at the border and apply the decision. No name, no biometrics, no case content.
/// Revision increases with every change, so the border system keeps the latest even out of order.
/// </summary>
public sealed record BorderAuthorisationRecord(
    string AuthorisationNumber,
    int Revision,
    string Status,
    string ProductCode,
    DateTimeOffset ValidFrom,
    DateTimeOffset ValidUntil,
    int MaxStayDays,
    string DocumentType,
    string DocumentIssuingCountry,
    string DocumentNumber,
    string Nationality,
    bool FastTrack = false);

/// <summary>Write-back of authorisations to the destination's national border system (FR-INT-002).</summary>
public interface IBorderSystemProvider
{
    /// <summary>Returns the border system's reference. Throws <see cref="ProviderUnavailableException"/> when it cannot be reached.</summary>
    Task<string> PublishAsync(BorderAuthorisationRecord record, CancellationToken cancellationToken);
}

/// <summary>
/// What the destination's national ETA or eVisa system receives about a linked authorisation (ADR-033 R2).
/// The national record is the legal authorisation; VNTI's record and credential reference it. Revision
/// increases with every change (issue, suspension, revocation, re-link), so the latest is kept.
/// </summary>
public sealed record NationalAuthorisationRecord(
    string AuthorisationNumber,
    int Revision,
    string Status,
    string ProductCode,
    DateTimeOffset ValidFrom,
    DateTimeOffset ValidUntil,
    string DocumentType,
    string DocumentIssuingCountry,
    string DocumentNumber,
    string Nationality);

/// <summary>Registration of linked authorisations in the destination's national ETA or eVisa system (ADR-033 R2).</summary>
public interface INationalAuthorisationProvider
{
    /// <summary>Returns the national system's reference. Throws <see cref="ProviderUnavailableException"/> when it cannot be reached.</summary>
    Task<string> RegisterAsync(NationalAuthorisationRecord record, CancellationToken cancellationToken);
}

/// <summary>ADR-034: what the destination's identity provider needs to open a session for one application.</summary>
public sealed record IdentitySessionRequest(
    string Reference,
    string DocumentType,
    string IssuingCountry,
    string DocumentNumber,
    string GivenNames,
    string Surname,
    DateOnly DateOfBirth,
    string Nationality,
    Uri ResultUrl);

public sealed record IdentitySession(string SessionId, Uri SessionUrl);

/// <summary>
/// ADR-034: the destination's own identity verification for a traveller (chip read, selfie with liveness matched
/// to the chip photo), done in a session the provider hosts. The traveller's images and chip face stay with the
/// provider; it posts the outcomes to <see cref="IdentitySessionRequest.ResultUrl"/>, signed.
/// </summary>
public interface IIdentitySessionProvider
{
    /// <summary>Throws <see cref="ProviderUnavailableException"/> when the provider cannot be reached.</summary>
    Task<IdentitySession> StartAsync(IdentitySessionRequest request, CancellationToken cancellationToken);
}

/// <param name="Lines">ADR-073: the priced fee lines, sent only to the operator payment service (it settles per line and recipient).</param>
/// <param name="Reference">ADR-073: the application number, for the operator's records.</param>
public sealed record CheckoutRequest(Guid OrderId, decimal Amount, string Currency, string Description, Uri ReturnUrl, Uri WebhookUrl, IReadOnlyList<CheckoutLine>? Lines = null, string? Reference = null);

/// <summary>ADR-073: one priced fee line of a checkout; recipient is government or platform.</summary>
public sealed record CheckoutLine(string Code, string Label, string Recipient, string? AccountCode, decimal Amount, decimal? TaxRatePercent);

public sealed record Checkout(string CheckoutId, Uri CheckoutUrl);

/// <summary>Payment service provider: hosted checkout plus signed webhooks (FR-PAY).</summary>
public interface IPaymentProvider
{
    Task<Checkout> CreateCheckoutAsync(CheckoutRequest request, CancellationToken cancellationToken);

    /// <summary>Asks for a refund; the outcome arrives later as a signed refund.succeeded or refund.failed webhook.</summary>
    /// <returns>The provider's refund reference.</returns>
    Task<string> RefundAsync(RefundRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// The provider's own record of this merchant's checkouts created in the period, for reconciliation
    /// (FR-PAY-009). Throws <see cref="ProviderUnavailableException"/> when the provider cannot answer.
    /// </summary>
    Task<IReadOnlyList<ProviderPaymentRecord>> SettlementAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);
}

/// <summary>One checkout as the payment provider records it. Status "paid" means captured.</summary>
public sealed record ProviderPaymentRecord(string CheckoutId, Guid OrderId, string Status, decimal Amount, string Currency, decimal Refunded, bool ChargedBack);

/// <summary>The idempotency key makes a retried request refund once.</summary>
public sealed record RefundRequest(string CheckoutId, decimal Amount, string Currency, string IdempotencyKey);

public sealed record IdentityVerificationRequest(
    string TravellerRef,
    string DocumentType,
    string IssuingCountry,
    string DocumentNumber,
    string GivenNames,
    string Surname,
    DateOnly DateOfBirth,
    string FaceToken,
    IReadOnlyList<BiometricCapture>? AdditionalCaptures = null,
    PreviousDocument? PreviousDocument = null,
    byte[]? ReferencePortrait = null,
    bool PrintedPortrait = false);

/// <summary>
/// The passport the traveller held before (FR-ID-011): the home country's provider says whether the new passport
/// belongs to the same person, from its own national records (ADR-030). Replaces the home service face gallery's 1:1 check.
/// </summary>
public sealed record PreviousDocument(string DocumentType, string IssuingCountry, string DocumentNumber);

/// <summary>
/// A further biometric capture for the provider (FR-BIO-002): modality "fingerprint" or "iris" and the provider's
/// reference for the capture. Raw samples stay with the provider and the native app; VNTI keeps outcomes only.
/// </summary>
public sealed record BiometricCapture(string Modality, string Token);

public static class BiometricModalities
{
    public const string Face = "face";
    public const string Fingerprint = "fingerprint";
    public const string Iris = "iris";

    public static readonly IReadOnlyList<string> Additional = [Fingerprint, Iris];
}

public sealed record ProviderEvidence(string Kind, string Outcome, decimal? Confidence, string Reference, string? Modality = null, string? Method = null, decimal? Quality = null, string? ReasonCode = null);

/// <summary>
/// Why a check did not pass, as far as the traveller may be told. "details-differ" deliberately does not say which detail:
/// naming it would let someone holding another person's passport number find out their name or date of birth by trying.
/// </summary>
public static class EvidenceReasons
{
    public const string NotOnRegister = "not-on-register";
    public const string DetailsDiffer = "details-differ";
    public const string ExpiredOnRegister = "expired-on-register";
    public const string DocumentRejected = "document-rejected";

    /// <summary>Of VNTI's own chip check: the chip names another passport number, or the means to check it are missing here.</summary>
    public const string ChipNumberDiffers = "number-differs";
    public const string ChipNotCheckable = "not-checkable";

    /// <summary>The code when it is one of ours; anything else a provider sends is dropped.</summary>
    public static string? Known(string? code) => code is NotOnRegister or DetailsDiffer or ExpiredOnRegister or DocumentRejected ? code : null;
}

/// <summary>
/// Raw chip data groups read over NFC (FR-ID-015), base64: the Document Security Object and the data
/// groups by number (1 = MRZ, 2 = face). In production the native app reads the chip; in the pilot the
/// simulator synthesises it. VNTI verifies it itself (Passive Authentication), never the provider.
/// </summary>
/// <param name="AuthenticityToken">ADR-063: the home service's sealed challenge, with the chip's answers to it (base64).</param>
public sealed record ChipReadData(string Sod, IReadOnlyDictionary<int, string> DataGroups, string? AuthenticityToken = null, string? ActiveAuthenticationSignature = null, string? ChipAuthenticationResponse = null);

/// <summary>ADR-076: the pictures of the check, for officers to look at: the photo of the passport and the live selfie. Either may be missing.</summary>
public sealed record IdentityPhotos(byte[]? Passport, byte[]? Live);

public sealed record IdentityVerificationResult(string Provider, string ChipStatus, IReadOnlyList<ProviderEvidence> Evidence, ChipReadData? Chip = null, IdentityPhotos? Photos = null);

/// <summary>
/// KYC provider: document authenticity, chip Passive Authentication, liveness with injection and
/// deepfake detection (the provider's duty, SRS v1.2), and face match. ADR-076: it also returns the passport photo and the
/// selfie; videos, raw samples and templates stay with the provider.
/// </summary>
public interface IIdentityVerificationProvider
{
    /// <summary>Verifies with the registered provider <paramref name="providerId"/>. Throws <see cref="ProviderUnavailableException"/> on outage or timeout.</summary>
    Task<IdentityVerificationResult> VerifyAsync(string providerId, IdentityVerificationRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// ADR-083: the face on a picture of a passport page, cut out to the shape of a passport photo; null when the picture
    /// shows no face. A provider without this service is unavailable for it, like one that cannot be reached.
    /// </summary>
    Task<byte[]?> PortraitAsync(string providerId, byte[] picture, CancellationToken cancellationToken) => throw new ProviderUnavailableException(providerId);
}

/// <summary>A provider could not be reached or answered incompletely; callers must not treat it as a result.</summary>
public sealed class ProviderUnavailableException(string provider, Exception? inner = null) : Exception($"Provider '{provider}' is unavailable.", inner)
{
    public string Provider { get; } = provider;
}

public sealed record AssuranceEvidence(string Check, int Level, string Report);

/// <summary>
/// A provider registration (FR-KYC-002, 007): where it processes and stores data, how long it keeps
/// it, what independent assurance it showed, and which travellers it serves. Destinations accept or
/// reject evidence by these declarations, never by provider name.
/// </summary>
public sealed class ProviderRegistration
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Kind { get; set; } = "kyc";
    public List<string> ProcessingLocations { get; set; } = [];
    public List<string> StorageLocations { get; set; } = [];
    public int RetentionDays { get; set; }

    /// <summary>Biometric modalities the provider verifies (FR-BIO-002). Face is always required.</summary>
    public List<string> Modalities { get; set; } = [BiometricModalities.Face];

    /// <summary>Highest assurance level shown in an independent report, per check (for example liveness: 2).</summary>
    public List<AssuranceEvidence> Assurance { get; set; } = [];

    /// <summary>Nationalities (alpha-3) this provider is routed for. Empty: the default provider.</summary>
    public List<string> Nationalities { get; set; } = [];

    public int AssuranceFor(string check) => Assurance.Where(a => string.Equals(a.Check, check, StringComparison.OrdinalIgnoreCase)).Select(a => a.Level).DefaultIfEmpty(0).Max();
}


/// <summary>Transactional e-mail and SMS.</summary>
public interface INotificationProvider
{
    Task SendAsync(string to, string subject, string body, CancellationToken cancellationToken);
}

/// <summary>
/// Financial Document Intelligence (FR-FIN-004..007) and open-banking (FR-FIN-016) port. The provider
/// classifies and extracts with confidence and provenance; VNTI validates and derives assertions.
/// </summary>
public interface IFinancialEvidenceProvider
{
    /// <exception cref="ProviderUnavailableException">The provider did not answer or answered incompletely.</exception>
    Task<Services.Financial.FinancialExtraction> AnalyseDocumentAsync(string travellerRef, string fileName, string mediaType, byte[] content, CancellationToken cancellationToken);

    /// <exception cref="ProviderUnavailableException">The bank connection failed.</exception>
    Task<Services.Financial.FinancialExtraction> ReadOpenBankingAsync(string travellerRef, string bankId, string consentReference, CancellationToken cancellationToken);
}

/// <summary>Provider name of evidence VNTI produces itself (Passive Authentication at the home service), as opposed to an external provider.</summary>
public static class VntiEvidence
{
    public const string HomeProvider = "vnti-home";
}

/// <summary>What one physical card carries (ADR-035): no photo, biometrics, answers or financial data.</summary>
public sealed record CardPrintRequest(
    string CardNumber,
    int CardVersion,
    string HomeCountry,
    string GivenNames,
    string Surname,
    DateOnly DateOfBirth,
    string Nationality,
    string DocumentNumber,
    DateOnly? DocumentExpiresOn,
    DateTimeOffset ValidUntil,
    IReadOnlyList<CardPrintDestination> Destinations,
    ContactDetailsV1? Delivery = null);

public sealed record CardPrintDestination(string Country, DateTimeOffset ValidUntil);

/// <summary>The bureau's view of one order: Submitted, Printed, Dispatched, Delivered or Failed, with an optional note.</summary>
public sealed record CardPrintState(string Status, string? Detail);

/// <summary>
/// ADR-035: the home country's card print bureau. Each country's Business project registers its own; the pilot uses
/// the simulator. The home service submits an order and later reads its state (no inbound callback).
/// </summary>
public interface ICardPrintProvider
{
    Task<string> SubmitAsync(CardPrintRequest request, CancellationToken cancellationToken);

    Task<CardPrintState> StatusAsync(string reference, CancellationToken cancellationToken);
}

/// <summary>ADR-061: what the home service asks the residency country's register about a declared permit.</summary>
public sealed record ResidencePermitQuery(string PermitNumber, string Nationality, DateOnly DateOfBirth, string Surname);

/// <summary>Results of a residence permit check.</summary>
public static class ResidencePermitResults
{
    /// <summary>A permit with this number, holder and nationality exists and has not expired.</summary>
    public const string Valid = "valid";
    public const string Expired = "expired";
    public const string NotFound = "notFound";

    /// <summary>The number exists but the holder's details do not match.</summary>
    public const string Mismatch = "mismatch";
    public const string Revoked = "revoked";
}

/// <param name="Result">One of <see cref="ResidencePermitResults"/>.</param>
/// <param name="ValidUntil">The permit's expiry when found.</param>
/// <param name="Reference">The register's reference for the check, kept as evidence.</param>
public sealed record ResidencePermitCheck(string Result, DateOnly? ValidUntil, string Reference);

/// <summary>
/// ADR-061: the member country's own residence permit register (immigration records). Each country's Business project
/// registers its own; the pilot uses the simulator. Answers only whether the declared permit is valid, never other data.
/// </summary>
public interface IResidencePermitRegistry
{
    Task<ResidencePermitCheck> CheckAsync(ResidencePermitQuery query, CancellationToken cancellationToken);
}

/// <summary>A malware scanner's verdict on one uploaded document (O14).</summary>
public static class ScanVerdicts
{
    public const string Clean = "clean";
    public const string Infected = "infected";

    /// <summary>The scanner could not be reached or gave no answer.</summary>
    public const string Unavailable = "unavailable";

    /// <summary>No scanner is configured for this country.</summary>
    public const string NotScanned = "notScanned";
}

public sealed record DocumentScanResult(string Verdict, string Engine, string? Detail = null);

/// <summary>
/// O14: the country's malware scanner for documents travellers upload. The home service calls it before storing a file;
/// a country chooses the engine in its Business project. The pilot ships no engine: <c>none</c> stores files unscanned
/// (checked by type signature and size only, as before) and the simulator flags the EICAR test file.
/// </summary>
public interface IDocumentScanner
{
    string Engine { get; }

    Task<DocumentScanResult> ScanAsync(ReadOnlyMemory<byte> content, string mediaType, CancellationToken cancellationToken);
}

/// <summary>No scanner configured: every file is recorded as not scanned.</summary>
public sealed class NoDocumentScanner : IDocumentScanner
{
    public string Engine => "none";

    public Task<DocumentScanResult> ScanAsync(ReadOnlyMemory<byte> content, string mediaType, CancellationToken cancellationToken) =>
        Task.FromResult(new DocumentScanResult(ScanVerdicts.NotScanned, Engine));
}

/// <summary>
/// The simulator's scanner: flags a file that contains the industry-standard EICAR anti-malware test string, so the
/// refusal path can be tested end to end without real malware. Everything else is clean.
/// </summary>
public sealed class SimulatedDocumentScanner : IDocumentScanner
{
    private static readonly byte[] Eicar = "EICAR-STANDARD-ANTIVIRUS-TEST-FILE"u8.ToArray();

    public string Engine => "simulator";

    public Task<DocumentScanResult> ScanAsync(ReadOnlyMemory<byte> content, string mediaType, CancellationToken cancellationToken) =>
        Task.FromResult(content.Span.IndexOf(Eicar) >= 0
            ? new DocumentScanResult(ScanVerdicts.Infected, Engine, "EICAR test file")
            : new DocumentScanResult(ScanVerdicts.Clean, Engine));
}
