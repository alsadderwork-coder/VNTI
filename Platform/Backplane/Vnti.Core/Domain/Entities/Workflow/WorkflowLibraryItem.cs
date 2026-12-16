namespace Vnti.Core.Domain.Entities;

/// <summary>
/// Library state of a product or a reusable block across all its versions (ADR-045, as AMAN's workflow and block
/// headers): whether it is offered (products only), whether it is archived (hidden from the lists), and its
/// classifications. The versions themselves stay immutable once submitted.
/// </summary>
public class WorkflowLibraryItem
{
    public virtual Guid Id { get; protected set; }

    public virtual int Version { get; protected set; }

    public virtual string CountryCode { get; protected set; } = string.Empty;

    /// <summary>product or block (<see cref="Constants.WorkflowLibraryKinds"/>).</summary>
    public virtual string Kind { get; protected set; } = string.Empty;

    public virtual string Code { get; protected set; } = string.Empty;

    /// <summary>A product that is not active takes no new applications and is withdrawn from every home's catalogue.</summary>
    public virtual bool Active { get; set; }

    public virtual bool Archived { get; set; }

    /// <summary>JSON array of classification labels.</summary>
    public virtual string ClassificationsJson { get; set; } = "[]";

    public virtual string UpdatedBy { get; set; } = string.Empty;

    public virtual DateTimeOffset UpdatedAt { get; set; }

    protected WorkflowLibraryItem()
    {
    }

    public static WorkflowLibraryItem Create(Guid id, string countryCode, string kind, string code, string actor, DateTimeOffset now) => new()
    {
        Id = id,
        CountryCode = countryCode,
        Kind = kind,
        Code = code,
        Active = true,
        UpdatedBy = actor,
        UpdatedAt = now,
    };
}
