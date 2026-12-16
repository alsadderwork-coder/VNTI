namespace Vnti.Core.Domain.Entities;

/// <summary>
/// A per-person exception to their role (ADR-039, after AMAN's user permission overrides): grant or deny one
/// permission, from a start to an optional end, with a reason. Revoked rather than deleted, so the history stays.
/// </summary>
public class PermissionOverride
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual Guid AccountId { get; protected set; }
    public virtual string Permission { get; protected set; } = string.Empty;
    public virtual bool IsGrant { get; protected set; }
    public virtual DateTimeOffset StartsAt { get; protected set; }
    public virtual DateTimeOffset? EndsAt { get; protected set; }
    public virtual string Reason { get; protected set; } = string.Empty;
    public virtual string CreatedBy { get; protected set; } = string.Empty;
    public virtual DateTimeOffset CreatedAt { get; protected set; }
    public virtual string? RevokedBy { get; set; }
    public virtual DateTimeOffset? RevokedAt { get; set; }

    protected PermissionOverride()
    {
    }

    public virtual bool ActiveAt(DateTimeOffset at) => RevokedAt is null && StartsAt <= at && (EndsAt is null || EndsAt > at);

    public static PermissionOverride Create(Guid id, Guid accountId, string permission, bool grant, DateTimeOffset startsAt, DateTimeOffset? endsAt, string reason, string actor, DateTimeOffset now) => new()
    {
        Id = id,
        AccountId = accountId,
        Permission = permission,
        IsGrant = grant,
        StartsAt = startsAt,
        EndsAt = endsAt,
        Reason = reason,
        CreatedBy = actor,
        CreatedAt = now,
    };
}
