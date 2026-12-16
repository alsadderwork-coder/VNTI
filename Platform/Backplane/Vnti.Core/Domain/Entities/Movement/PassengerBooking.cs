namespace Vnti.Core.Domain.Entities;

/// <summary>
/// PNR: the expected itinerary from a booking (FR-MOV-002, 003). Never proof that travel occurred.
/// </summary>
public class PassengerBooking
{
    public virtual Guid Id { get; protected set; }
    public virtual string Source { get; protected set; } = string.Empty;
    public virtual string SourceRecordId { get; protected set; } = string.Empty;
    public virtual string BookingReference { get; protected set; } = string.Empty;
    public virtual string DocumentNumberLookup { get; protected set; } = string.Empty;
    public virtual string DocumentIssuingCountry { get; protected set; } = string.Empty;
    public virtual DateOnly ExpectedArrival { get; protected set; }
    public virtual DateOnly? ExpectedDeparture { get; protected set; }
    public virtual string? InboundFlight { get; protected set; }
    public virtual Guid? AuthorisationId { get; set; }
    public virtual DateTimeOffset ReceivedAt { get; protected set; }

    protected PassengerBooking()
    {
    }

    public static PassengerBooking Create(Guid id, string source, string sourceRecordId, string bookingReference, string documentNumberLookup, string issuingCountry, DateOnly expectedArrival, DateOnly? expectedDeparture, string? inboundFlight, DateTimeOffset now) => new()
    {
        Id = id,
        Source = source,
        SourceRecordId = sourceRecordId,
        BookingReference = bookingReference,
        DocumentNumberLookup = documentNumberLookup,
        DocumentIssuingCountry = issuingCountry,
        ExpectedArrival = expectedArrival,
        ExpectedDeparture = expectedDeparture,
        InboundFlight = inboundFlight,
        ReceivedAt = now,
    };
}
