using Vnti.Core.Domain.Enums;
namespace Vnti.Core.Domain.Entities;

/// <summary>
/// A trip the traveller declared in the app or portal (ADR-041 decision 1), kept by their home service with the
/// application it travels under. Nothing is read from a mailbox or calendar. Only the destination named receives it.
/// </summary>
public class TravellerTrip
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual Guid TravellerId { get; protected set; }
    public virtual Guid DraftId { get; protected set; }
    public virtual string Destination { get; protected set; } = string.Empty;

    /// <summary>air, sea or land (<see cref="Services.Catalogue.WorkflowFacts.TripModes"/>).</summary>
    public virtual string Mode { get; protected set; } = string.Empty;
    public virtual string? Carrier { get; protected set; }
    public virtual string? ServiceNumber { get; protected set; }
    public virtual DateOnly ArrivalDate { get; protected set; }
    public virtual string? BookingReference { get; protected set; }
    public virtual TripStatus Status { get; set; }

    /// <summary>Comma-separated reason codes from the destination when action is needed.</summary>
    public virtual string? Reasons { get; set; }
    public virtual DateTimeOffset? CheckedAt { get; set; }

    /// <summary>When the traveller was reminded before arrival (O15); one reminder per trip.</summary>
    public virtual DateTimeOffset? ReminderSentAt { get; set; }

    /// <summary>ADR-063 (walkthrough item 14): departure time, purpose code and stay of a "Get clearance" request, and whether the identity re-check passed.</summary>
    public virtual DateTimeOffset? DepartureAt { get; set; }
    public virtual string? Purpose { get; set; }
    public virtual int? StayDays { get; set; }
    public virtual bool IdentityRechecked { get; set; }

    /// <summary>ADR-087: the entry right this trip waited or waits for; null when none was needed or one was held already.</summary>
    public virtual Guid? EntryRightId { get; set; }
    public virtual DateTimeOffset CreatedAt { get; protected set; }
    public virtual DateTimeOffset UpdatedAt { get; set; }

    /// <summary>ADR-093: when the traveller confirmed that they travel with the passport of the approval.</summary>
    public virtual DateTimeOffset? PassportConfirmedAt { get; set; }

    protected TravellerTrip()
    {
    }

    public static TravellerTrip Create(Guid id, Guid travellerId, Guid draftId, string destination, string mode, string? carrier, string? serviceNumber, DateOnly arrivalDate, string? bookingReference, DateTimeOffset now) => new()
    {
        Id = id,
        TravellerId = travellerId,
        DraftId = draftId,
        Destination = destination,
        Mode = mode,
        Carrier = carrier,
        ServiceNumber = serviceNumber,
        ArrivalDate = arrivalDate,
        BookingReference = bookingReference,
        Status = TripStatus.Checking,
        CreatedAt = now,
        UpdatedAt = now,
    };
}
