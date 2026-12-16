namespace Vnti.Core.Domain.Entities;

/// <summary>
/// A staff role of this deployment (ADR-039, after AMAN's role editor): a name and the permissions it grants.
/// Seeded with the built-in roles; administrators edit the permissions and add roles of their own. The permission
/// codes come from the code catalogue, so a role can never grant something the software does not know.
/// </summary>
public class StaffRole
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual string Code { get; protected set; } = string.Empty;
    public virtual string Name { get; set; } = string.Empty;
    public virtual string? NameAr { get; set; }
    public virtual string? Description { get; set; }

    /// <summary>JSON array of permission codes.</summary>
    public virtual string PermissionsJson { get; set; } = "[]";

    /// <summary>Built-in roles cannot be deleted or renamed; their permissions can change, within the guard rails.</summary>
    public virtual bool BuiltIn { get; protected set; }

    public virtual bool Active { get; set; }
    public virtual string UpdatedBy { get; set; } = string.Empty;
    public virtual DateTimeOffset UpdatedAt { get; set; }

    protected StaffRole()
    {
    }

    public static StaffRole Create(Guid id, string code, string name, string? nameAr, string? description, string permissionsJson, bool builtIn, string actor, DateTimeOffset now) => new()
    {
        Id = id,
        Code = code,
        Name = name,
        NameAr = nameAr,
        Description = description,
        PermissionsJson = permissionsJson,
        BuiltIn = builtIn,
        Active = true,
        UpdatedBy = actor,
        UpdatedAt = now,
    };
}
