using Vnti.Core.Domain.Enums;
namespace Vnti.Core.Domain.Entities;

/// <summary>A reconciliation finding for review (FR-MOV-008). A discrepancy alone is never a violation.</summary>
public class MovementDiscrepancy
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual Guid AuthorisationId { get; protected set; }
    public virtual string SubjectId { get; protected set; } = string.Empty;
    public virtual DiscrepancyKind Kind { get; protected set; }

    /// <summary>Identifies the occurrence (for example the entry event id) so reconciliation is idempotent.</summary>
    public virtual string OccurrenceKey { get; protected set; } = string.Empty;
    public virtual string Detail { get; set; } = string.Empty;
    public virtual DiscrepancyStatus Status { get; set; }
    public virtual DateTimeOffset DetectedAt { get; protected set; }
    public virtual string? ReviewedBy { get; set; }
    public virtual string? ReviewNote { get; set; }
    public virtual DateTimeOffset? ReviewedAt { get; set; }

    protected MovementDiscrepancy()
    {
    }

    public static MovementDiscrepancy Create(Guid id, Guid authorisationId, string subjectId, DiscrepancyKind kind, string occurrenceKey, string detail, DateTimeOffset now) => new()
    {
        Id = id,
        AuthorisationId = authorisationId,
        SubjectId = subjectId,
        Kind = kind,
        OccurrenceKey = occurrenceKey,
        Detail = detail,
        Status = DiscrepancyStatus.Open,
        DetectedAt = now,
    };
}
