namespace Vnti.Core.Domain.Trips;

/// <summary>Where a declared trip stands, as the traveller sees it (ADR-041).</summary>
public enum TripStatus
{
    /// <summary>Sent to the destination; no answer yet.</summary>
    Checking,

    /// <summary>The destination found the authorisation valid for this trip. Not a guarantee of entry.</summary>
    Clear,

    /// <summary>The destination found something the traveller must act on; reason codes say what.</summary>
    ActionNeeded,

    /// <summary>The traveller removed the trip; a late answer is ignored.</summary>
    Cancelled,
}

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
    public virtual DateTimeOffset CreatedAt { get; protected set; }
    public virtual DateTimeOffset UpdatedAt { get; set; }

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

public enum TripCheckStatus
{
    /// <summary>Another trip check of the same application is running; this one starts when it ends.</summary>
    Queued,
    Running,
    Clear,
    ActionNeeded,
}

/// <summary>
/// The destination's pre-travel check of one declared trip (ADR-041 decisions 2 to 6): a record check, then the
/// product's trip path when it has one. Counted for operation contracts; never charged (decision 7).
/// </summary>
public class TripCheck
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual Guid ApplicationId { get; protected set; }

    /// <summary>The trip's id in the traveller's home service, echoed in the result.</summary>
    public virtual Guid HomeTripId { get; protected set; }
    public virtual string Mode { get; protected set; } = string.Empty;
    public virtual string? Carrier { get; protected set; }
    public virtual string? ServiceNumber { get; protected set; }
    public virtual DateOnly ArrivalDate { get; protected set; }
    public virtual TripCheckStatus Status { get; set; }
    public virtual string? Reasons { get; set; }
    public virtual DateTimeOffset RequestedAt { get; protected set; }

    /// <summary>When the trip path started; results recorded after it belong to this check.</summary>
    public virtual DateTimeOffset? StartedAt { get; set; }
    public virtual DateTimeOffset? CompletedAt { get; set; }

    protected TripCheck()
    {
    }

    public static TripCheck Create(Guid id, Guid applicationId, Guid homeTripId, string mode, string? carrier, string? serviceNumber, DateOnly arrivalDate, DateTimeOffset now) => new()
    {
        Id = id,
        ApplicationId = applicationId,
        HomeTripId = homeTripId,
        Mode = mode,
        Carrier = carrier,
        ServiceNumber = serviceNumber,
        ArrivalDate = arrivalDate,
        Status = TripCheckStatus.Queued,
        RequestedAt = now,
    };
}
