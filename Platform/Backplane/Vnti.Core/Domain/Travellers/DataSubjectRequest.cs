namespace Vnti.Core.Domain.Travellers;

/// <summary>Kinds of data subject request (FR-AUD-007) and profile correction (FR-ID-013).</summary>
public enum DataRequestKind
{
    Correction,
    Restriction,
    Deletion,
}

public enum DataRequestStatus
{
    Open,
    Approved,
    Rejected,
}

/// <summary>
/// A traveller's request about their own data in the home service vault, decided by a platform reviewer.
/// Corrections keep the details before and after, encrypted. Access and export are served at once
/// and only audited, so they have no request row. Destinations hold their own copies under their
/// own law; a request here never changes a node's records.
/// </summary>
public class DataSubjectRequest
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual Guid TravellerId { get; protected set; }
    public virtual DataRequestKind Kind { get; protected set; }
    public virtual DataRequestStatus Status { get; set; }
    public virtual string Reason { get; protected set; } = string.Empty;
    public virtual string? ProposedProtected { get; protected set; }
    public virtual string? BeforeProtected { get; set; }
    public virtual string? AfterProtected { get; set; }
    public virtual DateTimeOffset CreatedAt { get; protected set; }
    public virtual string? DecidedBy { get; set; }
    public virtual string? DecisionNote { get; set; }
    public virtual DateTimeOffset? DecidedAt { get; set; }
    public virtual DateTimeOffset? ErasureDueAt { get; set; }
    public virtual DateTimeOffset? ErasedAt { get; set; }

    protected DataSubjectRequest()
    {
    }

    public static DataSubjectRequest Create(Guid id, Guid travellerId, DataRequestKind kind, string reason, string? proposedProtected, DateTimeOffset now) => new()
    {
        Id = id,
        TravellerId = travellerId,
        Kind = kind,
        Status = DataRequestStatus.Open,
        Reason = reason,
        ProposedProtected = proposedProtected,
        CreatedAt = now,
    };
}
