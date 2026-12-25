using Vnti.Core.Domain.Enums;
namespace Vnti.Core.Domain.Entities;

/// <summary>
/// A passport without a chip waiting for, or decided by, an officer of the traveller's home country (ADR-079). It is
/// opened only after the live face check passed.
/// </summary>
public class DocumentReview
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual Guid TravellerId { get; protected set; }
    public virtual Guid DocumentId { get; protected set; }
    public virtual DocumentReviewStatus Status { get; set; }
    public virtual string? ReviewedBy { get; set; }

    /// <summary>What the officer wrote to the traveller; required unless the passport is accepted.</summary>
    public virtual string? Note { get; set; }
    public virtual DateTimeOffset CreatedAt { get; protected set; }
    public virtual DateTimeOffset? ResolvedAt { get; set; }

    protected DocumentReview()
    {
    }

    public static DocumentReview Create(Guid id, Guid travellerId, Guid documentId, DateTimeOffset now) => new()
    {
        Id = id,
        TravellerId = travellerId,
        DocumentId = documentId,
        Status = DocumentReviewStatus.Open,
        CreatedAt = now,
    };
}
