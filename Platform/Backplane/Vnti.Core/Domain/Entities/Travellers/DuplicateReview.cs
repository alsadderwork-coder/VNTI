using Vnti.Core.Domain.Enums;
namespace Vnti.Core.Domain.Entities;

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
