using Vnti.Core.Domain.Enums;
namespace Vnti.Core.Domain.Entities;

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

    /// <summary>ADR-063 (walkthrough item 14): the purpose code, stay and departure the traveller declared, and the identity re-check.</summary>
    public virtual string? Purpose { get; set; }
    public virtual int? StayDays { get; set; }
    public virtual DateTimeOffset? DepartureAt { get; set; }
    public virtual bool IdentityRechecked { get; set; }

    /// <summary>ADR-063: the officer who decided a trip held for review (auto-clear off), and the note to the traveller.</summary>
    public virtual string? DecidedBy { get; set; }

    /// <summary>ADR-093: why the officer decided as they did (staff only).</summary>
    public virtual string? DecisionNote { get; set; }

    /// <summary>ADR-093: when the traveller confirmed that they travel with the passport of the approval; null for trips from before.</summary>
    public virtual DateTimeOffset? PassportConfirmedAt { get; set; }

    /// <summary>ADR-093: what this country's own system answered about unpaid fines (none, unpaid, not-checked); null when it was not asked.</summary>
    public virtual string? FinesResult { get; set; }
    public virtual decimal? FinesAmount { get; set; }
    public virtual string? FinesCurrency { get; set; }
    public virtual string? FinesReference { get; set; }
    public virtual DateTimeOffset? FinesCheckedAt { get; set; }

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
