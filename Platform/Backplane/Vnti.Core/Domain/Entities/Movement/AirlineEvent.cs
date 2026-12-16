using Vnti.Core.Domain.Enums;
namespace Vnti.Core.Domain.Entities;

/// <summary>
/// API: an airline operational event (FR-MOV-002, 004). Never proof of a border crossing.
/// </summary>
public class AirlineEvent
{
    public virtual Guid Id { get; protected set; }
    public virtual string Source { get; protected set; } = string.Empty;
    public virtual string SourceEventId { get; protected set; } = string.Empty;
    public virtual string Flight { get; protected set; } = string.Empty;
    public virtual AirlineEventType EventType { get; protected set; }
    public virtual DateTimeOffset EventTime { get; protected set; }
    public virtual string DocumentNumberLookup { get; protected set; } = string.Empty;
    public virtual string DocumentIssuingCountry { get; protected set; } = string.Empty;
    public virtual Guid? AuthorisationId { get; set; }
    public virtual DateTimeOffset ReceivedAt { get; protected set; }

    protected AirlineEvent()
    {
    }

    public static AirlineEvent Create(Guid id, string source, string sourceEventId, string flight, AirlineEventType type, DateTimeOffset eventTime, string documentNumberLookup, string issuingCountry, DateTimeOffset now) => new()
    {
        Id = id,
        Source = source,
        SourceEventId = sourceEventId,
        Flight = flight,
        EventType = type,
        EventTime = eventTime,
        DocumentNumberLookup = documentNumberLookup,
        DocumentIssuingCountry = issuingCountry,
        ReceivedAt = now,
    };
}
