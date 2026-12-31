namespace Vnti.Core.Domain.Enums;

public enum TripCheckStatus
{
    /// <summary>Another trip check of the same application is running; this one starts when it ends.</summary>
    Queued,
    Running,
    Clear,
    ActionNeeded,

    /// <summary>ADR-063: the trip path was clean but the workflow does not clear trips by itself; an officer decides.</summary>
    AwaitingOfficer,

    /// <summary>ADR-098: the traveller cancelled the trip. It is kept, and nobody has to act on it.</summary>
    Cancelled,
}
