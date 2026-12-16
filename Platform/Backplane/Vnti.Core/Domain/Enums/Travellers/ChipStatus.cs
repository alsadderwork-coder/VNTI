using Vnti.Core.Domain.Entities;
namespace Vnti.Core.Domain.Enums;

/// <summary>Chip read outcome (FR-ID-015). Not present, not readable and not supported are not failures.</summary>
public enum ChipStatus
{
    Verified,
    Failed,
    NotPresent,
    NotReadable,
    NotSupported,

    /// <summary>Chip read, but Passive Authentication could not be decided with the trust material held (no approved CSCA or no current CRL). Not a failure.</summary>
    Unverifiable,
}
