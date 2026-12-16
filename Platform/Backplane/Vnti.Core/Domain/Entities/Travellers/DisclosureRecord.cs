using Vnti.Core.Domain.Enums;
namespace Vnti.Core.Domain.Entities;

/// <summary>
/// A disclosure reported by a destination node (FR-AUD-011): which verifier or carrier received which
/// fields, when and for what purpose. Submissions and cross-border answers are already recorded as
/// consents and routes; this table holds what only the node sees. A withheld entry keeps its legal basis
/// and is not shown to the traveller.
/// </summary>
public class DisclosureRecord
{
    public virtual Guid Id { get; protected set; }
    public virtual Guid TravellerId { get; protected set; }
    public virtual string Destination { get; protected set; } = string.Empty;
    public virtual string RecipientKind { get; protected set; } = string.Empty;
    public virtual string Recipient { get; protected set; } = string.Empty;
    public virtual string Purpose { get; protected set; } = string.Empty;
    public virtual string Fields { get; protected set; } = string.Empty;
    public virtual DateTimeOffset OccurredAt { get; protected set; }
    public virtual string? WithheldLegalBasis { get; protected set; }
    public virtual DateTimeOffset RecordedAt { get; protected set; }

    protected DisclosureRecord()
    {
    }

    public static DisclosureRecord Create(Guid id, Guid travellerId, string destination, string recipientKind, string recipient, string purpose, IEnumerable<string> fields, DateTimeOffset occurredAt, string? withheldLegalBasis, DateTimeOffset now) => new()
    {
        Id = id,
        TravellerId = travellerId,
        Destination = destination,
        RecipientKind = recipientKind,
        Recipient = recipient,
        Purpose = purpose,
        Fields = string.Join(',', fields),
        OccurredAt = occurredAt,
        WithheldLegalBasis = withheldLegalBasis,
        RecordedAt = now,
    };
}
