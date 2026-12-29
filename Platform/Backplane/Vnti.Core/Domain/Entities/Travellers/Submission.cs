using Vnti.Core.Domain.Enums;
namespace Vnti.Core.Domain.Entities;

/// <summary>
/// One submission of a traveller to several countries (ADR-021, ADR-049): who approves first, how it is paid,
/// and its internal and external status, derived from its drafts. The drafts stay the per-country applications.
/// </summary>
public class Submission
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual Guid TravellerId { get; protected set; }
    public virtual FirstApprovalKind FirstApproval { get; protected set; }

    /// <summary>Two-letter code of the country that approves first.</summary>
    public virtual string FirstApprover { get; protected set; } = string.Empty;

    public virtual Guid? FirstApprovalDraftId { get; set; }

    /// <summary><c>perCountry</c> or <c>single</c> (<see cref="Constants.PaymentModes"/>), as the first approver published it.</summary>
    public virtual string PaymentMode { get; protected set; } = Constants.PaymentModes.PerCountry;
    public virtual SubmissionInternalStatus InternalStatus { get; set; }
    public virtual SubmissionExternalStatus ExternalStatus { get; set; }

    /// <summary>When every application had a final status.</summary>
    public virtual DateTimeOffset? CompletedAt { get; set; }

    /// <summary>When the card and wallet copies were released (ADR-049 decision 8).</summary>
    public virtual DateTimeOffset? CardReleasedAt { get; set; }

    /// <summary>ADR-083: the traveller discarded or replaced this application before paying it.</summary>
    public virtual DateTimeOffset? DiscardedAt { get; set; }
    public virtual DateTimeOffset CreatedAt { get; protected set; }
    public virtual DateTimeOffset UpdatedAt { get; set; }

    protected Submission()
    {
    }

    public static Submission Create(Guid id, Guid travellerId, FirstApprovalKind firstApproval, string firstApprover, string paymentMode, DateTimeOffset now) => new()
    {
        Id = id,
        TravellerId = travellerId,
        FirstApproval = firstApproval,
        FirstApprover = firstApprover,
        PaymentMode = paymentMode,
        InternalStatus = SubmissionInternalStatus.AwaitingFirstApproval,
        ExternalStatus = SubmissionExternalStatus.InProgress,
        CreatedAt = now,
        UpdatedAt = now,
    };
}
