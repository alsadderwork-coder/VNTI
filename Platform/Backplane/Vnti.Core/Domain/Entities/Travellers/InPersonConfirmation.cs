namespace Vnti.Core.Domain.Entities;

/// <summary>
/// ADR-061 decision 5: a member country's border confirmed the traveller in person, at the first entry it recorded on
/// an authorisation that was partially verified. A fact, kept once per country; each destination decides whether it
/// trusts other countries' confirmations. No network-wide flag is derived from it.
/// </summary>
public class InPersonConfirmation
{
    public virtual Guid Id { get; protected set; }
    public virtual Guid TravellerId { get; protected set; }

    /// <summary>Deployment country code of the member whose border confirmed the person.</summary>
    public virtual string Country { get; protected set; } = string.Empty;

    /// <summary>When the entry happened, as the border reported it.</summary>
    public virtual DateTimeOffset ConfirmedAt { get; protected set; }

    /// <summary>The application (draft) the entry was recorded on.</summary>
    public virtual Guid DraftId { get; protected set; }

    public virtual DateTimeOffset RecordedAt { get; protected set; }

    protected InPersonConfirmation()
    {
    }

    public static InPersonConfirmation Create(Guid id, Guid travellerId, string country, DateTimeOffset confirmedAt, Guid draftId, DateTimeOffset recordedAt) => new()
    {
        Id = id,
        TravellerId = travellerId,
        Country = country,
        ConfirmedAt = confirmedAt,
        DraftId = draftId,
        RecordedAt = recordedAt,
    };
}
