using Vnti.Core.Domain.Enums;
namespace Vnti.Core.Domain.Entities;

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
