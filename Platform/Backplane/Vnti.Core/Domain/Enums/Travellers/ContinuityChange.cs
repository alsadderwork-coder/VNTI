using Vnti.Core.Domain.Entities;
namespace Vnti.Core.Domain.Enums;

/// <summary>What a continuity case carries over to the new travel document (FR-ID-011).</summary>
public enum ContinuityChange
{
    /// <summary>A new passport with the same name and nationality.</summary>
    Renewal,
    Name,
    Nationality,
    NameAndNationality,
}
