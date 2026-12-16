using Vnti.Core.Domain.Entities;
namespace Vnti.Core.Domain.Enums;

/// <summary>Kinds of data subject request (FR-AUD-007) and profile correction (FR-ID-013).</summary>
public enum DataRequestKind
{
    Correction,
    Restriction,
    Deletion,
}
