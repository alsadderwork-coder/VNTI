namespace Vnti.Core.Domain.Settings;

public enum SettingsStatus
{
    Draft,
    AwaitingActivation,
    Active,
    Inactive,
}

/// <summary>
/// A version of this deployment's portal settings (ADR-039, after AMAN's system preferences): branding and case
/// handling defaults. One version is active; a new one is drafted, submitted, and activated by a second
/// administrator. Governance settings (programme participation, legal basis, retention periods) are not here: they
/// stay in deployment configuration because countries agree them (ADR-028, FR-AUD-004).
/// </summary>
public class CountrySettingsVersion
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual int VersionNumber { get; protected set; }
    public virtual string Name { get; set; } = string.Empty;
    public virtual string? Description { get; set; }
    public virtual SettingsStatus Status { get; set; }

    /// <summary>The settings as a JSON object (see <c>CountrySettingsBody</c>).</summary>
    public virtual string BodyJson { get; set; } = "{}";

    public virtual string CreatedBy { get; protected set; } = string.Empty;
    public virtual DateTimeOffset CreatedAt { get; protected set; }
    public virtual string? SubmittedBy { get; set; }
    public virtual DateTimeOffset? SubmittedAt { get; set; }
    public virtual string? ActivatedBy { get; set; }
    public virtual DateTimeOffset? ActivatedAt { get; set; }

    protected CountrySettingsVersion()
    {
    }

    public static CountrySettingsVersion Create(Guid id, int versionNumber, string name, string? description, string bodyJson, string actor, DateTimeOffset now) => new()
    {
        Id = id,
        VersionNumber = versionNumber,
        Name = name,
        Description = description,
        BodyJson = bodyJson,
        Status = SettingsStatus.Draft,
        CreatedBy = actor,
        CreatedAt = now,
    };
}
