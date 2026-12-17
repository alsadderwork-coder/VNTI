namespace Vnti.Core.Domain.Entities;

/// <summary>
/// Attribute rules on one staff account (ADR-055, after AMAN's user contexts): roles held on top of the main role,
/// the networks the person may work from, the period the account may be used in, and the highest risk level of case the
/// person may grant (AMAN's maximum approval risk). Checked at sign-in, on every request and on every grant. Its id is
/// the account's id. No row means no extra rule.
/// </summary>
public class AccountAccess
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }

    /// <summary>JSON array of role codes held as well as the account's main role.</summary>
    public virtual string ExtraRolesJson { get; set; } = "[]";

    /// <summary>JSON array of IP addresses and CIDR ranges; empty means any network.</summary>
    public virtual string NetworksJson { get; set; } = "[]";

    public virtual DateTimeOffset? AccessFrom { get; set; }
    public virtual DateTimeOffset? AccessUntil { get; set; }

    /// <summary>low, medium, high or critical; null means no ceiling.</summary>
    public virtual string? MaxGrantRisk { get; set; }

    public virtual string UpdatedBy { get; set; } = string.Empty;
    public virtual DateTimeOffset UpdatedAt { get; set; }

    protected AccountAccess()
    {
    }

    public virtual bool InWindow(DateTimeOffset at) => (AccessFrom is null || AccessFrom <= at) && (AccessUntil is null || AccessUntil > at);

    public static AccountAccess Create(Guid accountId, string actor, DateTimeOffset now) => new()
    {
        Id = accountId,
        UpdatedBy = actor,
        UpdatedAt = now,
    };
}
