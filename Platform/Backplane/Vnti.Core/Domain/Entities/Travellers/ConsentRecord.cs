using Vnti.Core.Domain.Constants;
namespace Vnti.Core.Domain.Entities;

/// <summary>Consent for one destination application and purpose (FR-FED, SRS 4.1 consent).</summary>
public class ConsentRecord
{
    public virtual Guid Id { get; protected set; }
    public virtual Guid TravellerId { get; protected set; }
    public virtual string Destination { get; protected set; } = string.Empty;
    public virtual Guid DraftId { get; protected set; }
    public virtual string Purpose { get; protected set; } = string.Empty;
    public virtual string DisclosedFields { get; protected set; } = string.Empty;
    public virtual DateTimeOffset GrantedAt { get; protected set; }
    public virtual DateTimeOffset? WithdrawnAt { get; set; }

    /// <summary>The consent wording the traveller saw (FR-AUD-005 version), from <see cref="ConsentNotices"/>.</summary>
    public virtual string NoticeVersion { get; protected set; } = ConsentNotices.Unversioned;

    /// <summary>ADR-098: the version of the terms agreed to with it; 0: the demo text; null: given before there were terms, or without them.</summary>
    public virtual int? TermsVersion { get; set; }

    protected ConsentRecord()
    {
    }

    public static ConsentRecord Create(Guid id, Guid travellerId, string destination, Guid draftId, string purpose, string disclosedFields, DateTimeOffset now, string noticeVersion = ConsentNotices.Unversioned) => new()
    {
        NoticeVersion = noticeVersion,
        Id = id,
        TravellerId = travellerId,
        Destination = destination,
        DraftId = draftId,
        Purpose = purpose,
        DisclosedFields = disclosedFields,
        GrantedAt = now,
    };
}
