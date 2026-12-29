namespace Vnti.Core.Domain.Enums;

/// <summary>Where a declared trip stands, as the traveller sees it (ADR-041).</summary>
public enum TripStatus
{
    /// <summary>Sent to the destination; no answer yet.</summary>
    Checking,

    /// <summary>The destination found the authorisation valid for this trip. Not a guarantee of entry.</summary>
    Clear,

    /// <summary>The destination found something the traveller must act on; reason codes say what.</summary>
    ActionNeeded,

    /// <summary>
    /// ADR-087: the identity check of the trip passed, but the traveller's nationality needs an entry right that is not
    /// issued yet. Nothing was sent for clearance; that happens by itself when the right is issued.
    /// </summary>
    WaitingEntryRight,

    /// <summary>The traveller removed the trip; a late answer is ignored.</summary>
    Cancelled,
}
