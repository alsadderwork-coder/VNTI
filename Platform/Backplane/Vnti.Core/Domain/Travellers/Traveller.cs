namespace Vnti.Core.Domain.Travellers;

/// <summary>Profile lifecycle (SRS 7.1 step 8, FR-ID-012).</summary>
public enum ProfileStatus
{
    Incomplete,
    IdentityPending,
    DuplicateReview,
    Active,
    CorrectionRequired,
    Suspended,

    /// <summary>A new passport or a name or nationality change awaits a platform reviewer (FR-ID-011).</summary>
    ContinuityReview,
}

/// <summary>
/// The reusable traveller profile in the home service vault. Id is the VNTI Traveller ID: random, not
/// derived from any personal data (FR-ID-003). Personal fields are encrypted at field level.
/// </summary>
public class Traveller
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual Guid AccountId { get; protected set; }
    public virtual ProfileStatus Status { get; set; }
    public virtual string? GivenNamesProtected { get; set; }
    public virtual string? SurnameProtected { get; set; }
    public virtual string? DateOfBirthProtected { get; set; }
    public virtual string? Nationality { get; set; }

    /// <summary>
    /// Keyed HMAC of the normalised surname, given names, date of birth and nationality (FR-ID-012, ADR-030): an exact
    /// match with another profile of this home service holds activation for a reviewer. No biometric gallery.
    /// </summary>
    public virtual string? IdentityLookup { get; set; }

    /// <summary>Why this home service vets the traveller (ADR-030/031): "home" for its own nationals, "visited" for a non-member national.</summary>
    public virtual string? VettingBasis { get; set; }

    /// <summary>Employer or sponsoring organisation (ADR-028), encrypted JSON; sent only where a product asks for it.</summary>
    public virtual string? EmployerProtected { get; set; }
    public virtual DateTimeOffset? EmployerUpdatedAt { get; set; }

    /// <summary>Language for notifications (FR-NOT-002); the portal language the traveller last chose.</summary>
    public virtual string PreferredLanguage { get; set; } = "en";
    public virtual DateTimeOffset CreatedAt { get; protected set; }
    public virtual DateTimeOffset UpdatedAt { get; set; }

    protected Traveller()
    {
    }

    public static Traveller Create(Guid id, Guid accountId, string preferredLanguage, DateTimeOffset now) => new()
    {
        Id = id,
        AccountId = accountId,
        PreferredLanguage = preferredLanguage,
        Status = ProfileStatus.Incomplete,
        CreatedAt = now,
        UpdatedAt = now,
    };
}

public enum DocumentStatus
{
    Active,
    Superseded,
    Expired,
    Cancelled,
}

/// <summary>Chip read outcome (FR-ID-015). Not present, not readable and not supported are not failures.</summary>
public enum ChipStatus
{
    Verified,
    Failed,
    NotPresent,
    NotReadable,
    NotSupported,

    /// <summary>Chip read, but Passive Authentication could not be decided with the trust material held (no approved CSCA or no current CRL). Not a failure.</summary>
    Unverifiable,
}

/// <summary>
/// A travel document of the traveller. The number is stored encrypted plus a keyed HMAC for exact
/// matching (10.2); replacement creates a new record and supersedes the old one (FR-ID-010).
/// </summary>
public class TravelDocument
{
    public virtual Guid Id { get; protected set; }
    public virtual Guid TravellerId { get; protected set; }
    public virtual string DocumentType { get; protected set; } = string.Empty;
    public virtual string IssuingCountry { get; protected set; } = string.Empty;
    public virtual string NumberProtected { get; set; } = string.Empty;
    public virtual string NumberLookup { get; set; } = string.Empty;
    public virtual DateOnly ExpiresOn { get; protected set; }
    public virtual DocumentStatus Status { get; set; }
    public virtual ChipStatus ChipStatus { get; set; }
    public virtual Guid? SupersededBy { get; set; }
    public virtual DateTimeOffset AddedAt { get; protected set; }

    /// <summary>Document Security Object read from the chip (FR-ID-015), base64 DER. Holds hashes and the Document Signer certificate only.</summary>
    public virtual string? ChipSod { get; set; }

    /// <summary>DG1 (MRZ) read from the chip, encrypted. DG2 (face image) is not kept after verification and deduplication.</summary>
    public virtual string? ChipDg1Protected { get; set; }

    /// <summary>SHA-256 thumbprint of the CSCA the Document Signer chained to, when Passive Authentication passed.</summary>
    public virtual string? ChipCscaThumbprint { get; set; }

    public virtual string? ChipDetail { get; set; }
    public virtual DateTimeOffset? ChipCheckedAt { get; set; }

    protected TravelDocument()
    {
    }

    public static TravelDocument Create(Guid id, Guid travellerId, string documentType, string issuingCountry, string numberProtected, string numberLookup, DateOnly expiresOn, DateTimeOffset now) => new()
    {
        Id = id,
        TravellerId = travellerId,
        DocumentType = documentType,
        IssuingCountry = issuingCountry,
        NumberProtected = numberProtected,
        NumberLookup = numberLookup,
        ExpiresOn = expiresOn,
        Status = DocumentStatus.Active,
        ChipStatus = ChipStatus.NotPresent,
        AddedAt = now,
    };
}

public enum EvidenceKind
{
    DocumentAuthenticity,
    ChipPassiveAuthentication,
    Liveness,
    FaceMatch,
    /// <summary>Duplicate-profile check (FR-ID-012). Since ADR-030 an exact identity lookup, no biometric search.</summary>
    Deduplication,

    /// <summary>The home country's provider established that the new passport belongs to the person who held the previous one (FR-ID-011, ADR-030).</summary>
    IdentityContinuity,

    /// <summary>Injection attack and deepfake detection, the provider's duty (FR-BIO-008).</summary>
    InjectionDetection,

    /// <summary>Fingerprint verification by the provider, where the provider and national law allow it (FR-BIO-002).</summary>
    FingerprintMatch,

    /// <summary>Iris verification by the provider, where the provider and national law allow it (FR-BIO-002).</summary>
    IrisMatch,
}

/// <summary>Outcome of a check. Unavailable never means passed (FR-SEC-008, NFR-AVL-003).</summary>
public enum EvidenceOutcome
{
    Passed,
    Failed,
    Inconclusive,
    Unavailable,

    /// <summary>The provider returned no outcome for this check. Never read as clear (FR-BIO-008).</summary>
    NotChecked,
}

/// <summary>Immutable evidence with provenance (ADR-005). Confidence is kept separate from the outcome.</summary>
public class EvidenceRecord
{
    public virtual Guid Id { get; protected set; }
    public virtual Guid TravellerId { get; protected set; }
    public virtual Guid? DocumentId { get; protected set; }
    public virtual EvidenceKind Kind { get; protected set; }
    public virtual EvidenceOutcome Outcome { get; protected set; }
    public virtual decimal? Confidence { get; protected set; }
    public virtual string Provider { get; protected set; } = string.Empty;
    public virtual string ProviderReference { get; protected set; } = string.Empty;
    public virtual DateTimeOffset ObservedAt { get; protected set; }
    public virtual DateTimeOffset? ValidUntil { get; protected set; }

    /// <summary>Biometric modality (face, fingerprint, iris) where the evidence is biometric (FR-BIO-004).</summary>
    public virtual string? Modality { get; set; }

    /// <summary>Method, for example passive or active liveness, 1:1 match against the chip image.</summary>
    public virtual string? Method { get; set; }

    /// <summary>Capture quality reported by the provider, 0 to 1.</summary>
    public virtual decimal? Quality { get; set; }

    /// <summary>Where the provider processed the data, from its registration (FR-KYC-007).</summary>
    public virtual string? ProcessingLocation { get; set; }

    /// <summary>The provider's declared assurance level for this kind of check (FR-KYC-007).</summary>
    public virtual int? AssuranceLevel { get; set; }

    /// <summary>The member country whose provider ran the check (ADR-030/031).</summary>
    public virtual string? VettingCountry { get; set; }

    /// <summary>"home" or "visited" (VettingBases).</summary>
    public virtual string? VettingBasis { get; set; }

    protected EvidenceRecord()
    {
    }

    public static EvidenceRecord Create(Guid id, Guid travellerId, Guid? documentId, EvidenceKind kind, EvidenceOutcome outcome, decimal? confidence, string provider, string providerReference, DateTimeOffset observedAt, DateTimeOffset? validUntil) => new()
    {
        Id = id,
        TravellerId = travellerId,
        DocumentId = documentId,
        Kind = kind,
        Outcome = outcome,
        Confidence = confidence,
        Provider = provider,
        ProviderReference = providerReference,
        ObservedAt = observedAt,
        ValidUntil = validUntil,
    };
}

public enum ReviewStatus
{
    Open,
    PendingConfirmation,
    ClearedDistinct,
    ConfirmedDuplicate,
}

/// <summary>A candidate duplicate found by the identity lookup (FR-ID-012, ADR-030). Never merged automatically.</summary>
public class DuplicateReview
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual Guid TravellerId { get; protected set; }
    public virtual Guid CandidateTravellerId { get; protected set; }
    public virtual decimal Score { get; protected set; }
    public virtual ReviewStatus Status { get; set; }
    public virtual string? ProposedBy { get; set; }
    public virtual string? ProposedReason { get; set; }
    public virtual DateTimeOffset? ProposedAt { get; set; }
    public virtual string? ResolvedBy { get; set; }
    public virtual string? Reason { get; set; }
    public virtual DateTimeOffset CreatedAt { get; protected set; }
    public virtual DateTimeOffset? ResolvedAt { get; set; }

    protected DuplicateReview()
    {
    }

    public static DuplicateReview Create(Guid id, Guid travellerId, Guid candidateTravellerId, decimal score, DateTimeOffset now) => new()
    {
        Id = id,
        TravellerId = travellerId,
        CandidateTravellerId = candidateTravellerId,
        Score = score,
        Status = ReviewStatus.Open,
        CreatedAt = now,
    };
}

/// <summary>Per-destination pseudonymous subject id (FR-ID-018). The mapping exists only in the vault.</summary>
public class SubjectMapping
{
    public virtual Guid Id { get; protected set; }
    public virtual Guid TravellerId { get; protected set; }
    public virtual string Destination { get; protected set; } = string.Empty;
    public virtual string SubjectId { get; protected set; } = string.Empty;

    protected SubjectMapping()
    {
    }

    public static SubjectMapping Create(Guid id, Guid travellerId, string destination, string subjectId) => new()
    {
        Id = id,
        TravellerId = travellerId,
        Destination = destination,
        SubjectId = subjectId,
    };
}

/// <summary>Consent for one destination application and purpose (FR-FED, SRS 4.1 consent).</summary>
public class ConsentRecord
{
    public virtual Guid Id { get; protected set; }
    public virtual Guid TravellerId { get; protected set; }
    public virtual string Destination { get; protected set; } = string.Empty;
    public virtual Guid DraftId { get; protected set; }
    public virtual string Purpose { get; protected set; } = string.Empty;
    public virtual string DisclosedFields { get; protected set; } = string.Empty;
    public virtual DateTimeOffset GrantedAt { get; protected set; }
    public virtual DateTimeOffset? WithdrawnAt { get; set; }

    /// <summary>The consent wording the traveller saw (FR-AUD-005 version), from <see cref="ConsentNotices"/>.</summary>
    public virtual string NoticeVersion { get; protected set; } = ConsentNotices.Unversioned;

    protected ConsentRecord()
    {
    }

    public static ConsentRecord Create(Guid id, Guid travellerId, string destination, Guid draftId, string purpose, string disclosedFields, DateTimeOffset now, string noticeVersion = ConsentNotices.Unversioned) => new()
    {
        NoticeVersion = noticeVersion,
        Id = id,
        TravellerId = travellerId,
        Destination = destination,
        DraftId = draftId,
        Purpose = purpose,
        DisclosedFields = disclosedFields,
        GrantedAt = now,
    };
}

/// <summary>
/// A name variant of a traveller (FR-ID-005): the name in another script, an alias or a former name,
/// with the transliteration scheme when the traveller states one. Self-declared, encrypted in the vault.
/// The profile's primary name stays the Latin form used on the travel document.
/// </summary>
public class TravellerName
{
    public virtual Guid Id { get; protected set; }
    public virtual Guid TravellerId { get; protected set; }
    public virtual string Script { get; protected set; } = string.Empty;
    public virtual string Purpose { get; protected set; } = string.Empty;
    public virtual string GivenNamesProtected { get; protected set; } = string.Empty;
    public virtual string SurnameProtected { get; protected set; } = string.Empty;
    public virtual string? TransliterationScheme { get; protected set; }
    public virtual DateTimeOffset AddedAt { get; protected set; }

    protected TravellerName()
    {
    }

    public static TravellerName Create(Guid id, Guid travellerId, string script, string purpose, string givenNamesProtected, string surnameProtected, string? transliterationScheme, DateTimeOffset now) => new()
    {
        Id = id,
        TravellerId = travellerId,
        Script = script,
        Purpose = purpose,
        GivenNamesProtected = givenNamesProtected,
        SurnameProtected = surnameProtected,
        TransliterationScheme = transliterationScheme,
        AddedAt = now,
    };
}

/// <summary>Why a home service vets a traveller (ADR-030/031).</summary>
public static class VettingBases
{
    /// <summary>The traveller is a national of the home service's country.</summary>
    public const string Home = "home";

    /// <summary>A national of a non-member country who chose the member country they visited last (no proof asked).</summary>
    public const string Visited = "visited";

    /// <summary>
    /// ADR-034: a national of a non-member country who has never visited a member and declared that this country is their
    /// first. No home or earlier-visit vetting stands behind them; destinations verify them in their own workflow.
    /// </summary>
    public const string FirstVisit = "firstVisit";
}

/// <summary>
/// Versions of the consent wording shown to travellers (FR-AUD-005). A new version is added when the wording
/// changes, so each consent record shows which text was agreed to.
/// </summary>
public static class ConsentNotices
{
    /// <summary>Records made before the wording was versioned, and consents given without a traveller-facing text.</summary>
    public const string Unversioned = "unversioned";

    /// <summary>Submission consent stating that the registering country's service sees the applications (ADR-037, 15 December 2026).</summary>
    public const string SubmissionHomeVisibility = "submission-2026-12-15";
}
