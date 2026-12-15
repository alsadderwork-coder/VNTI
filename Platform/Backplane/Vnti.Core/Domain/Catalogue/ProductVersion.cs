namespace Vnti.Core.Domain.Catalogue;

public enum ProductVersionStatus
{
    Draft,
    AwaitingApproval,
    Published,
    Retired,
}

/// <summary>
/// One version of a destination's authorisation product (SRS 8, FR-CAT). The definition (fees,
/// questions, policy rules, workflow) is immutable once published; a change is a new version.
/// Applications pin the version they were submitted against.
/// </summary>
public class ProductVersion
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual string CountryCode { get; protected set; } = string.Empty;
    public virtual string ProductCode { get; protected set; } = string.Empty;
    public virtual int VersionNumber { get; protected set; }
    public virtual string Name { get; set; } = string.Empty;
    public virtual ProductVersionStatus Status { get; set; }
    public virtual string DefinitionJson { get; set; } = "{}";
    public virtual string CreatedBy { get; protected set; } = string.Empty;
    public virtual DateTimeOffset CreatedAt { get; protected set; }
    public virtual string? SubmittedBy { get; set; }
    public virtual DateTimeOffset? SubmittedAt { get; set; }
    public virtual string? PublishedBy { get; set; }
    public virtual DateTimeOffset? PublishedAt { get; set; }

    /// <summary>ADR-038 C3: what changed in this version, required on submission and shown on the versions page.</summary>
    public virtual string? ChangeNote { get; set; }

    /// <summary>
    /// ADR-038 C7: the definition as the author designed it, with block steps, kept when submission copies the blocks
    /// into <see cref="DefinitionJson"/>. A new version starts from this. Null when the version has no block steps.
    /// </summary>
    public virtual string? DesignJson { get; set; }

    protected ProductVersion()
    {
    }

    public static ProductVersion Create(Guid id, string countryCode, string productCode, int versionNumber, string name, string definitionJson, string createdBy, DateTimeOffset now) => new()
    {
        Id = id,
        CountryCode = countryCode,
        ProductCode = productCode,
        VersionNumber = versionNumber,
        Name = name,
        Status = ProductVersionStatus.Draft,
        DefinitionJson = definitionJson,
        CreatedBy = createdBy,
        CreatedAt = now,
    };
}
