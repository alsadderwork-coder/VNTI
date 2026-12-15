namespace Vnti.Core.Domain.Movement;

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

public enum AirlineEventType
{
    CheckedIn,
    Boarded,
    Departed,
    Arrived,
    NoShow,
    Cancelled,
}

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

public enum MovementDirection
{
    Entry,
    Exit,
}

public enum MovementState
{
    Active,
    Corrected,
    Reversed,
}

/// <summary>
/// An actual border crossing from an authorised national border-control source (FR-MOV-005, 006).
/// Corrections and reversals arrive as new events that point at the one they replace; the original
/// row keeps its data and changes state only (FR-MOV-007, 012).
/// </summary>
public class MovementEvent
{
    public virtual Guid Id { get; protected set; }
    public virtual string Source { get; protected set; } = string.Empty;
    public virtual string SourceEventId { get; protected set; } = string.Empty;
    public virtual MovementDirection Direction { get; protected set; }
    public virtual DateTimeOffset EventTime { get; protected set; }
    public virtual string SourceTimeZone { get; protected set; } = string.Empty;
    public virtual DateTimeOffset IngestedAt { get; protected set; }
    public virtual string Checkpoint { get; protected set; } = string.Empty;
    public virtual string CountryCode { get; protected set; } = string.Empty;

    /// <summary>Masked document reference for display (last four characters); matching uses the keyed lookup.</summary>
    public virtual string DocumentReference { get; protected set; } = string.Empty;
    public virtual string DocumentNumberLookup { get; protected set; } = string.Empty;
    public virtual string DocumentIssuingCountry { get; protected set; } = string.Empty;
    public virtual string? IdentityVerificationRef { get; protected set; }
    public virtual MovementState State { get; set; }
    public virtual string? CorrectsSourceEventId { get; protected set; }
    public virtual Guid? AuthorisationId { get; set; }

    protected MovementEvent()
    {
    }

    public static MovementEvent Create(
        Guid id, string source, string sourceEventId, MovementDirection direction, DateTimeOffset eventTime, string sourceTimeZone, DateTimeOffset now,
        string checkpoint, string countryCode, string documentReference, string documentNumberLookup, string issuingCountry, string? identityVerificationRef, string? correctsSourceEventId) => new()
    {
        Id = id,
        Source = source,
        SourceEventId = sourceEventId,
        Direction = direction,
        EventTime = eventTime,
        SourceTimeZone = sourceTimeZone,
        IngestedAt = now,
        Checkpoint = checkpoint,
        CountryCode = countryCode,
        DocumentReference = documentReference,
        DocumentNumberLookup = documentNumberLookup,
        DocumentIssuingCountry = issuingCountry,
        IdentityVerificationRef = identityVerificationRef,
        State = MovementState.Active,
        CorrectsSourceEventId = correctsSourceEventId,
    };
}

public enum DiscrepancyKind
{
    /// <summary>A booking expected an arrival that no entry event matches.</summary>
    ExpectedEntryNotObserved,

    /// <summary>An entry has no exit and the permitted stay has passed. Not an overstay (FR-MOV-010).</summary>
    ExitNotRecorded,

    /// <summary>Recorded stays exceed the permitted stay. Not a violation until reviewed (FR-MOV-011).</summary>
    OverstayCandidate,

    /// <summary>An entry beyond the product's entry limit (ADR-040). Not a violation until reviewed.</summary>
    EntryLimitExceeded,
}

public enum DiscrepancyStatus
{
    Open,
    Dismissed,

    /// <summary>Established by an authorised officer under the destination's rules (FR-MOV-011).</summary>
    Established,
}

/// <summary>A reconciliation finding for review (FR-MOV-008). A discrepancy alone is never a violation.</summary>
public class MovementDiscrepancy
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual Guid AuthorisationId { get; protected set; }
    public virtual string SubjectId { get; protected set; } = string.Empty;
    public virtual DiscrepancyKind Kind { get; protected set; }

    /// <summary>Identifies the occurrence (for example the entry event id) so reconciliation is idempotent.</summary>
    public virtual string OccurrenceKey { get; protected set; } = string.Empty;
    public virtual string Detail { get; set; } = string.Empty;
    public virtual DiscrepancyStatus Status { get; set; }
    public virtual DateTimeOffset DetectedAt { get; protected set; }
    public virtual string? ReviewedBy { get; set; }
    public virtual string? ReviewNote { get; set; }
    public virtual DateTimeOffset? ReviewedAt { get; set; }

    protected MovementDiscrepancy()
    {
    }

    public static MovementDiscrepancy Create(Guid id, Guid authorisationId, string subjectId, DiscrepancyKind kind, string occurrenceKey, string detail, DateTimeOffset now) => new()
    {
        Id = id,
        AuthorisationId = authorisationId,
        SubjectId = subjectId,
        Kind = kind,
        OccurrenceKey = occurrenceKey,
        Detail = detail,
        Status = DiscrepancyStatus.Open,
        DetectedAt = now,
    };
}
