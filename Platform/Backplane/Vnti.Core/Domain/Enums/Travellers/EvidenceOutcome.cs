using Vnti.Core.Domain.Entities;
namespace Vnti.Core.Domain.Enums;

/// <summary>Outcome of a check. Unavailable never means passed (FR-SEC-008, NFR-AVL-003).</summary>
public enum EvidenceOutcome
{
    Passed,
    Failed,
    Inconclusive,
    Unavailable,

    /// <summary>The provider returned no outcome for this check. Never read as clear (FR-BIO-008).</summary>
    NotChecked,
}
