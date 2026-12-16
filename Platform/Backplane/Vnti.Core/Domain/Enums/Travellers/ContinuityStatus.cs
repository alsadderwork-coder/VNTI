using Vnti.Core.Domain.Entities;
namespace Vnti.Core.Domain.Enums;

public enum ContinuityStatus
{
    /// <summary>A name or nationality change was requested; the new passport has not been verified yet.</summary>
    AwaitingVerification,

    /// <summary>Resolved automatically: every continuity check passed.</summary>
    Resolved,

    /// <summary>Ambiguous: a platform reviewer decides. The profile is on hold meanwhile.</summary>
    Review,
    Approved,
    Rejected,
    Withdrawn,
}
