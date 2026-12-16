namespace Vnti.Core.Domain.Enums;

public enum ReviewTaskStatus
{
    Open,
    Claimed,
    Completed,

    /// <summary>Closed without a decision: the run returned to an earlier step or was terminated (ADR-045).</summary>
    Cancelled,
}
