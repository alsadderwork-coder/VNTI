namespace Vnti.Core.Domain.Entities;

/// <summary>
/// ADR-059: a form in this country's forms library (as AMAN's Form): a unique code, a name per language and the layout
/// as JSON. A service names forms by code per applicant nationality; submitting a service version for publication
/// copies the layout in, so changing or deleting a library form never changes a submitted or published version.
/// </summary>
public class CountryForm
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual string CountryCode { get; protected set; } = string.Empty;
    public virtual string Code { get; protected set; } = string.Empty;

    /// <summary>LocalText JSON: the name per language.</summary>
    public virtual string NameJson { get; set; } = "{}";
    public virtual string? Description { get; set; }

    /// <summary>FormLayout JSON.</summary>
    public virtual string LayoutJson { get; set; } = "{}";
    public virtual string CreatedBy { get; protected set; } = string.Empty;
    public virtual DateTimeOffset CreatedAt { get; protected set; }
    public virtual string UpdatedBy { get; set; } = string.Empty;
    public virtual DateTimeOffset UpdatedAt { get; set; }

    protected CountryForm()
    {
    }

    public static CountryForm Create(Guid id, string countryCode, string code, string nameJson, string? description, string layoutJson, string actor, DateTimeOffset now) => new()
    {
        Id = id,
        CountryCode = countryCode,
        Code = code,
        NameJson = nameJson,
        Description = description,
        LayoutJson = layoutJson,
        CreatedBy = actor,
        CreatedAt = now,
        UpdatedBy = actor,
        UpdatedAt = now,
    };
}
