namespace Vnti.Core.Domain.Enums;

public enum TripCheckStatus
{
    /// <summary>Another trip check of the same application is running; this one starts when it ends.</summary>
    Queued,
    Running,
    Clear,
    ActionNeeded,
}
