using Vnti.Core.Domain.Entities;
namespace Vnti.Core.Domain.Enums;

/// <summary>Profile lifecycle (SRS 7.1 step 8, FR-ID-012).</summary>
public enum ProfileStatus
{
    Incomplete,
    IdentityPending,
    DuplicateReview,
    Active,
    CorrectionRequired,
    Suspended,

    /// <summary>A new passport or a name or nationality change awaits a platform reviewer (FR-ID-011).</summary>
    ContinuityReview,

    /// <summary>A passport without a chip passed the other checks and awaits an officer of this country (ADR-079).</summary>
    DocumentReview,
}
