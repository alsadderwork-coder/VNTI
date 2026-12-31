using Vnti.Core.Domain.Contracts;
using Vnti.Core.Domain.Enums;
namespace Vnti.Core.Domain.Entities;

/// <summary>
/// One application to this destination. The node holds only what the traveller consented to
/// disclose (the submission package), under a per-destination subject id, never the VNTI Traveller ID.
/// </summary>
public class DestinationApplication : ISearchable
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual string CountryCode { get; protected set; } = string.Empty;
    public virtual string ApplicationNumber { get; protected set; } = string.Empty;
    public virtual string SubjectId { get; protected set; } = string.Empty;
    /// <summary>The draft id at the traveller's home service (ADR-031); correlates every message about this application.</summary>
    public virtual Guid HomeDraftId { get; protected set; }

    /// <summary>The traveller's home service (ADR-031), the only deployment that may send messages about this application and the one that receives its status.</summary>
    public virtual string HomeDeployment { get; set; } = string.Empty;
    public virtual Guid SubmissionId { get; protected set; }
    public virtual Guid ProductVersionId { get; protected set; }
    public virtual string ProductCode { get; protected set; } = string.Empty;
    public virtual int ProductVersionNumber { get; protected set; }
    public virtual bool Expedited { get; protected set; }
    public virtual ApplicationStatus Status { get; set; }
    public virtual string PackageProtected { get; set; } = string.Empty;
    public virtual string DocumentNumberLookup { get; set; } = string.Empty;

    /// <summary>ADR-063 (walkthrough item 5): keyed HMAC of name, date of birth and nationality, to find this country's own earlier decisions on the person.</summary>
    public virtual string? IdentityLookup { get; set; }
    public virtual string ApplicantNameProtected { get; set; } = string.Empty;

    /// <summary>OP item 2: keyed HMAC of the normalised full name and of the surname, for exact name search.</summary>
    public virtual string? NameLookup { get; set; }

    public virtual string? SurnameLookup { get; set; }

    /// <summary>OP item 19: keyed HMAC of passport number, issuing country and date of birth; another member's direct request matches on it.</summary>
    public virtual string? PersonLookup { get; set; }
    public virtual string Nationality { get; protected set; } = string.Empty;
    public virtual DateTimeOffset ReceivedAt { get; protected set; }
    public virtual DateTimeOffset UpdatedAt { get; set; }
    public virtual DateTimeOffset? DecidedAt { get; set; }

    /// <summary>Decision target for this tier, set when the fee is paid (FR-PAY-014); null when the product sets none.</summary>
    public virtual DateTimeOffset? DecisionDueAt { get; set; }

    /// <summary>ADR-098: when the last quarter of the time to decide begins; the case is shown in orange and the staff are told.</summary>
    public virtual DateTimeOffset? DecisionWarnAt { get; set; }

    /// <summary>ADR-098: since when the time to decide stands still, because the traveller has to answer; null: it runs.</summary>
    public virtual DateTimeOffset? DecisionPausedAt { get; set; }

    /// <summary>ADR-098: the staff were told that the last quarter began, and that the case is late.</summary>
    public virtual DateTimeOffset? DecisionWarnedAt { get; set; }

    public virtual DateTimeOffset? DecisionLateToldAt { get; set; }

    /// <summary>Set when the retention policy removed the case content (FR-AUD-004); the decision record stays.</summary>
    public virtual DateTimeOffset? ContentRedactedAt { get; set; }

    /// <summary>A legal hold keeps the case content past its retention period until a supervisor lifts it.</summary>
    public virtual bool LegalHold { get; set; }

    public virtual string? LegalHoldReason { get; set; }

    /// <summary>The traveller marked this destination as a priority in a multi-destination submission (ADR-028); orders the queue after the decision target.</summary>
    public virtual bool Priority { get; set; }

    /// <summary>ADR-083: the traveller discarded it before paying. It is not work for an officer, and a payment that still arrives is returned.</summary>
    public virtual bool Discarded { get; set; }

    /// <summary>ADR-049 decision 5: this country's risk level (low, medium, high, critical); never sent to another country.</summary>
    public virtual string? RiskLevel { get; set; }

    public virtual int? RiskLikelihood { get; set; }

    public virtual int? RiskSeverity { get; set; }

    /// <summary>ADR-069: the matrix that produced <see cref="RiskLevel"/>: DEFAULT, or a library code and version (CODE v3).</summary>
    public virtual string? RiskMatrix { get; set; }

    /// <summary>The criteria that matched, as JSON, for the officer.</summary>
    public virtual string? RiskJson { get; set; }

    public virtual DateTimeOffset? RiskAssessedAt { get; set; }

    /// <summary>ADR-090: the matrix as it was at the assessment (JSON of <c>RiskGrid</c>), so the officer sees the cell the level came from.</summary>
    public virtual string? RiskGridJson { get; set; }

    /// <summary>ADR-090: the employers the traveller replaced after applying, newest last (encrypted JSON list of <c>PreviousEmployer</c>).</summary>
    public virtual string? PreviousEmployersProtected { get; set; }

    /// <summary>ADR-049 decision 4: the first approving country collected this application's fee (JSON of <c>PrepaidV1</c>).</summary>
    public virtual string? PrepaidJson { get; set; }

    /// <summary>ADR-049 decision 4: as the first approver, the fees this country collects for the waiting destinations (JSON list of <c>CollectV1</c>).</summary>
    public virtual string? CollectJson { get; set; }

    /// <summary>The part of the payment collected for other countries, in this country's currency.</summary>
    public virtual decimal? MemberShare { get; set; }

    /// <summary>ADR-092: when the traveller answered the latest question; null again after a decision or a new question. Shown as "Resubmitted".</summary>
    public virtual DateTimeOffset? ResubmittedAt { get; set; }

    /// <summary>ADR-095: other countries wait for this country's decision; null for applications from before.</summary>
    public virtual bool? FirstApprover { get; set; }

    /// <summary>ADR-097: it renews an earlier approval of this country; null for applications from before.</summary>
    public virtual bool? Renewal { get; set; }

    protected DestinationApplication()
    {
    }

    public static DestinationApplication Create(
        Guid id,
        string countryCode,
        string applicationNumber,
        string subjectId,
        Guid homeDraftId,
        Guid submissionId,
        Guid productVersionId,
        string productCode,
        int productVersionNumber,
        bool expedited,
        string packageProtected,
        string documentNumberLookup,
        string applicantNameProtected,
        string nationality,
        DateTimeOffset now) => new()
    {
        Id = id,
        CountryCode = countryCode,
        ApplicationNumber = applicationNumber,
        SubjectId = subjectId,
        HomeDraftId = homeDraftId,
        SubmissionId = submissionId,
        ProductVersionId = productVersionId,
        ProductCode = productCode,
        ProductVersionNumber = productVersionNumber,
        Expedited = expedited,
        Status = ApplicationStatus.Received,
        PackageProtected = packageProtected,
        DocumentNumberLookup = documentNumberLookup,
        ApplicantNameProtected = applicantNameProtected,
        Nationality = nationality,
        ReceivedAt = now,
        UpdatedAt = now,
    };
}
