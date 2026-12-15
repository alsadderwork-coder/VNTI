namespace Vnti.Core.Domain.Assessments;

public enum CheckStatus
{
    Completed,
    Unavailable,
}

/// <summary>Result of an external check called by the workflow (screening, SLTD). Unavailable never means clear.</summary>
public class ExternalCheck
{
    public virtual Guid Id { get; protected set; }
    public virtual Guid ApplicationId { get; protected set; }
    public virtual string CheckKind { get; protected set; } = string.Empty;
    public virtual CheckStatus Status { get; protected set; }
    public virtual string Provider { get; protected set; } = string.Empty;
    public virtual string? ProviderReference { get; protected set; }
    public virtual string ResultCode { get; protected set; } = string.Empty;
    public virtual string? Detail { get; protected set; }
    public virtual DateTimeOffset CompletedAt { get; protected set; }

    protected ExternalCheck()
    {
    }

    public static ExternalCheck Create(Guid id, Guid applicationId, string checkKind, CheckStatus status, string provider, string? providerReference, string resultCode, string? detail, DateTimeOffset now) => new()
    {
        Id = id,
        ApplicationId = applicationId,
        CheckKind = checkKind,
        Status = status,
        Provider = provider,
        ProviderReference = providerReference,
        ResultCode = resultCode,
        Detail = detail,
        CompletedAt = now,
    };
}

/// <summary>The five assessment dimensions (SRS pillars). Findings are reported per dimension, never combined.</summary>
public enum AssessmentDimension
{
    Identity,
    Biometric,
    SecurityCompliance,
    Financial,
    ImmigrationTravel,
}

/// <summary>Finding outcome. There is no score and no aggregate (ADR-008).</summary>
public enum FindingOutcome
{
    Satisfied,
    NotSatisfied,
    Unknown,
    ReviewRequired,
}

/// <summary>
/// One rule's finding for one application, with its explanation and the evidence it used. Evidence
/// confidence stays on the evidence; the finding states what the rule concluded.
/// </summary>
public class AssessmentFinding
{
    public virtual Guid Id { get; protected set; }
    public virtual Guid ApplicationId { get; protected set; }
    public virtual int Round { get; protected set; }
    public virtual AssessmentDimension Dimension { get; protected set; }
    public virtual string RuleId { get; protected set; } = string.Empty;
    public virtual FindingOutcome Outcome { get; protected set; }
    public virtual string Explanation { get; protected set; } = string.Empty;
    public virtual string? EvidenceRef { get; protected set; }
    public virtual int ProductVersionNumber { get; protected set; }
    public virtual DateTimeOffset CreatedAt { get; protected set; }

    protected AssessmentFinding()
    {
    }

    public static AssessmentFinding Create(Guid id, Guid applicationId, int round, AssessmentDimension dimension, string ruleId, FindingOutcome outcome, string explanation, string? evidenceRef, int productVersionNumber, DateTimeOffset now) => new()
    {
        Id = id,
        ApplicationId = applicationId,
        Round = round,
        Dimension = dimension,
        RuleId = ruleId,
        Outcome = outcome,
        Explanation = explanation,
        EvidenceRef = evidenceRef,
        ProductVersionNumber = productVersionNumber,
        CreatedAt = now,
    };
}

public enum ScreeningHitStatus
{
    Unresolved,
    Confirmed,
    FalsePositive,
    Stale,
}

/// <summary>
/// One candidate record from one screening source, kept with its provenance (FR-SEC-002, 004):
/// source, source kind, list version, match attributes, confidence, time and the officer's resolution.
/// Never shown to the traveller (FR-SEC-007).
/// </summary>
public class ScreeningHit
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual Guid ApplicationId { get; protected set; }
    public virtual Guid CheckId { get; protected set; }
    public virtual string Source { get; protected set; } = string.Empty;
    public virtual string SourceKind { get; protected set; } = string.Empty;
    public virtual string ListVersion { get; protected set; } = string.Empty;
    public virtual string MatchType { get; protected set; } = string.Empty;
    public virtual decimal Confidence { get; protected set; }
    public virtual string MatchAttributes { get; protected set; } = string.Empty;
    public virtual string Signature { get; protected set; } = string.Empty;
    public virtual DateTimeOffset ObservedAt { get; protected set; }
    public virtual ScreeningHitStatus Status { get; set; }
    public virtual string? ResolvedBy { get; set; }
    public virtual string? Resolution { get; set; }
    public virtual DateTimeOffset? ResolvedAt { get; set; }

    protected ScreeningHit()
    {
    }

    public static ScreeningHit Create(Guid id, Guid applicationId, Guid checkId, string source, string sourceKind, string listVersion, string matchType, decimal confidence, string matchAttributes, string signature, DateTimeOffset now) => new()
    {
        Id = id,
        ApplicationId = applicationId,
        CheckId = checkId,
        Source = source,
        SourceKind = sourceKind,
        ListVersion = listVersion,
        MatchType = matchType,
        Confidence = confidence,
        MatchAttributes = matchAttributes,
        Signature = signature,
        ObservedAt = now,
        Status = ScreeningHitStatus.Unresolved,
    };
}
