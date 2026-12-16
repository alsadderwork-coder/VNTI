using Vnti.Core.Domain.Enums;
namespace Vnti.Core.Domain.Entities;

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
