namespace Vnti.Core.Domain.Enums;

public enum TrustAnchorStatus
{
    /// <summary>Imported, waiting for a second platform administrator.</summary>
    PendingApproval,
    Active,
    Withdrawn,
}
