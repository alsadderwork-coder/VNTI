namespace Vnti.Core.Domain.Travellers;

public enum TravellerCardStatus
{
    Active,
    Superseded,
    Cancelled,
}

/// <summary>
/// The traveller's pre-clearance card, issued by the home service (ADR-035, like the ABTC home economy): one per
/// travel document, five years at most and never past the document. The card lists the destinations that granted
/// an authorisation; the card itself grants nothing. A reprint makes the next card version.
/// </summary>
public class TravellerCard
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual Guid TravellerId { get; protected set; }
    public virtual Guid DocumentId { get; protected set; }
    public virtual string HomeCountry { get; protected set; } = string.Empty;
    public virtual string CardNumber { get; protected set; } = string.Empty;
    public virtual int CardVersion { get; set; }
    public virtual TravellerCardStatus Status { get; set; }
    public virtual DateTimeOffset IssuedAt { get; protected set; }
    public virtual DateTimeOffset ValidUntil { get; protected set; }

    protected TravellerCard()
    {
    }

    public static TravellerCard Create(Guid id, Guid travellerId, Guid documentId, string homeCountry, string cardNumber, DateTimeOffset issuedAt, DateTimeOffset validUntil) => new()
    {
        Id = id,
        TravellerId = travellerId,
        DocumentId = documentId,
        HomeCountry = homeCountry,
        CardNumber = cardNumber,
        CardVersion = 1,
        Status = TravellerCardStatus.Active,
        IssuedAt = issuedAt,
        ValidUntil = validUntil,
    };
}

public enum CardPrintStatus
{
    Requested,
    Submitted,
    Printed,
    Dispatched,
    Delivered,
    Failed,
}

/// <summary>
/// One physical print of one card version (ADR-035). The content sent to the print bureau is kept as printed, so
/// later grants or a later product version never change what an order says.
/// </summary>
public class CardPrintOrder
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual Guid CardId { get; protected set; }
    public virtual Guid TravellerId { get; protected set; }
    public virtual int CardVersion { get; protected set; }
    public virtual string Reason { get; protected set; } = string.Empty;
    public virtual string ContentJson { get; protected set; } = string.Empty;
    public virtual CardPrintStatus Status { get; set; }
    public virtual string? ProviderReference { get; set; }
    public virtual string? Detail { get; set; }
    public virtual DateTimeOffset RequestedAt { get; protected set; }
    public virtual DateTimeOffset UpdatedAt { get; set; }

    protected CardPrintOrder()
    {
    }

    public static CardPrintOrder Create(Guid id, Guid cardId, Guid travellerId, int cardVersion, string reason, string contentJson, DateTimeOffset now) => new()
    {
        Id = id,
        CardId = cardId,
        TravellerId = travellerId,
        CardVersion = cardVersion,
        Reason = reason,
        ContentJson = contentJson,
        Status = CardPrintStatus.Requested,
        RequestedAt = now,
        UpdatedAt = now,
    };
}
