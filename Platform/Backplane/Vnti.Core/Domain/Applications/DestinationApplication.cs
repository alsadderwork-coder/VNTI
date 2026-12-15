namespace Vnti.Core.Domain.Applications;

/// <summary>Case lifecycle in the destination node (SRS 7.3, ADR-021).</summary>
public enum ApplicationStatus
{
    Received,
    AwaitingPayment,
    InAssessment,
    InformationRequested,
    UnderReview,
    UnderReconsideration,
    Granted,
    Refused,
    Withdrawn,
}

/// <summary>
/// One application to this destination. The node holds only what the traveller consented to
/// disclose (the submission package), under a per-destination subject id, never the VNTI Traveller ID.
/// </summary>
public class DestinationApplication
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
    public virtual string ApplicantNameProtected { get; set; } = string.Empty;
    public virtual string Nationality { get; protected set; } = string.Empty;
    public virtual DateTimeOffset ReceivedAt { get; protected set; }
    public virtual DateTimeOffset UpdatedAt { get; set; }
    public virtual DateTimeOffset? DecidedAt { get; set; }

    /// <summary>Decision target for this tier, set when the fee is paid (FR-PAY-014); null when the product sets none.</summary>
    public virtual DateTimeOffset? DecisionDueAt { get; set; }

    /// <summary>Set when the retention policy removed the case content (FR-AUD-004); the decision record stays.</summary>
    public virtual DateTimeOffset? ContentRedactedAt { get; set; }

    /// <summary>A legal hold keeps the case content past its retention period until a supervisor lifts it.</summary>
    public virtual bool LegalHold { get; set; }

    public virtual string? LegalHoldReason { get; set; }

    /// <summary>The traveller marked this destination as a priority in a multi-destination submission (ADR-028); orders the queue after the decision target.</summary>
    public virtual bool Priority { get; set; }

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

/// <summary>Append-only status history of an application (FR-AUD, explainability).</summary>
public class ApplicationEvent
{
    public virtual Guid Id { get; protected set; }
    public virtual Guid ApplicationId { get; protected set; }
    public virtual ApplicationStatus? FromStatus { get; protected set; }
    public virtual ApplicationStatus ToStatus { get; protected set; }
    public virtual string Actor { get; protected set; } = string.Empty;
    public virtual string? Reason { get; protected set; }
    public virtual DateTimeOffset OccurredAt { get; protected set; }

    protected ApplicationEvent()
    {
    }

    public static ApplicationEvent Create(Guid id, Guid applicationId, ApplicationStatus? from, ApplicationStatus to, string actor, string? reason, DateTimeOffset now) => new()
    {
        Id = id,
        ApplicationId = applicationId,
        FromStatus = from,
        ToStatus = to,
        Actor = actor,
        Reason = reason,
        OccurredAt = now,
    };
}

public enum DecisionOutcome
{
    Grant,
    Refuse,
}

/// <summary>First decision, or the decision on a reconsideration request (FR-APP-014).</summary>
public enum DecisionStage
{
    Initial,
    Reconsideration,
}

/// <summary>A decision with its reason and the rule version used (FR-DEC). Automated decisions can only grant.</summary>
public class Decision
{
    public virtual Guid Id { get; protected set; }
    public virtual Guid ApplicationId { get; protected set; }
    public virtual DecisionOutcome Outcome { get; protected set; }
    public virtual bool Automated { get; protected set; }
    public virtual string DecidedBy { get; protected set; } = string.Empty;
    public virtual string ReasonCode { get; protected set; } = string.Empty;
    public virtual string? ReasonText { get; protected set; }
    public virtual int ProductVersionNumber { get; protected set; }
    public virtual DecisionStage Stage { get; protected set; }
    public virtual DateTimeOffset DecidedAt { get; protected set; }

    protected Decision()
    {
    }

    public static Decision Create(Guid id, Guid applicationId, DecisionOutcome outcome, bool automated, string decidedBy, string reasonCode, string? reasonText, int productVersionNumber, DateTimeOffset now, DecisionStage stage = DecisionStage.Initial)
    {
        if (automated && outcome == DecisionOutcome.Refuse)
        {
            throw new InvalidOperationException("An automated decision may grant but never refuse (SRS 9.2).");
        }

        return new()
        {
            Id = id,
            ApplicationId = applicationId,
            Outcome = outcome,
            Automated = automated,
            DecidedBy = decidedBy,
            ReasonCode = reasonCode,
            ReasonText = reasonText,
            ProductVersionNumber = productVersionNumber,
            DecidedAt = now,
            Stage = stage,
        };
    }
}

public enum InformationRequestStatus
{
    Open,
    Answered,
    Expired,
}

/// <summary>Request for further information to the applicant (FR-APP RFI).</summary>
public class InformationRequest
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual Guid ApplicationId { get; protected set; }
    public virtual string Question { get; protected set; } = string.Empty;
    public virtual string RequestedBy { get; protected set; } = string.Empty;
    public virtual DateTimeOffset RequestedAt { get; protected set; }
    public virtual DateTimeOffset RespondBy { get; protected set; }
    public virtual InformationRequestStatus Status { get; set; }
    public virtual string? Response { get; set; }
    public virtual DateTimeOffset? RespondedAt { get; set; }

    protected InformationRequest()
    {
    }

    public static InformationRequest Create(Guid id, Guid applicationId, string question, string requestedBy, DateTimeOffset now, DateTimeOffset respondBy) => new()
    {
        Id = id,
        ApplicationId = applicationId,
        Question = question,
        RequestedBy = requestedBy,
        RequestedAt = now,
        RespondBy = respondBy,
        Status = InformationRequestStatus.Open,
    };
}
