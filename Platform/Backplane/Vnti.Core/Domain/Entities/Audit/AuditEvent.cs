using Vnti.Core.Domain.Common;
namespace Vnti.Core.Domain.Entities;

/// <summary>
/// One append-only, hash-chained audit record (SRS FR-AUD-003, ADR-014).
/// State and construction only; hashing and chaining live in the audit service.
/// </summary>
public class AuditEvent
{
    public virtual Guid Id { get; protected set; }
    public virtual long Sequence { get; protected set; }
    public virtual DateTimeOffset OccurredAt { get; protected set; }
    public virtual string? CountryCode { get; protected set; }
    public virtual string ActorId { get; protected set; } = string.Empty;
    public virtual string? ActorRole { get; protected set; }
    public virtual string Action { get; protected set; } = string.Empty;
    public virtual string? TargetType { get; protected set; }
    public virtual string? TargetId { get; protected set; }
    public virtual string Outcome { get; protected set; } = string.Empty;
    public virtual string? Reason { get; protected set; }
    public virtual string? Purpose { get; protected set; }
    public virtual string? CorrelationId { get; protected set; }
    public virtual string PreviousHash { get; protected set; } = string.Empty;
    public virtual string Hash { get; protected set; } = string.Empty;

    protected AuditEvent()
    {
    }

    public static AuditEvent Create(
        Guid id,
        long sequence,
        DateTimeOffset occurredAt,
        AuditEntry entry,
        string previousHash,
        string hash) => new()
    {
        Id = id,
        Sequence = sequence,
        OccurredAt = occurredAt,
        CountryCode = entry.CountryCode,
        ActorId = entry.ActorId,
        ActorRole = entry.ActorRole,
        Action = entry.Action,
        TargetType = entry.TargetType,
        TargetId = entry.TargetId,
        Outcome = entry.Outcome,
        Reason = entry.Reason,
        Purpose = entry.Purpose,
        CorrelationId = entry.CorrelationId,
        PreviousHash = previousHash,
        Hash = hash,
    };
}
