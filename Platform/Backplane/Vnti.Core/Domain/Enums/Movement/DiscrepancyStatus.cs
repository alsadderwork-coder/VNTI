namespace Vnti.Core.Domain.Enums;

public enum DiscrepancyStatus
{
    Open,
    Dismissed,

    /// <summary>Established by an authorised officer under the destination's rules (FR-MOV-011).</summary>
    Established,
}
