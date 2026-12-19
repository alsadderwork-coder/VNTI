using Vnti.Core.Domain.Enums;
namespace Vnti.Core.Domain.Entities;

/// <summary>
/// One version of an activity of this country's catalogue (OP item 28, after AMAN's activities): HTTP, Notification,
/// Document or Additional information. Drafts change, a second supervisor publishes, a published version never
/// changes; product versions copy the published configuration in when they are submitted.
/// </summary>
public class WorkflowActivityDefinition
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual string CountryCode { get; protected set; } = string.Empty;
    public virtual string Code { get; protected set; } = string.Empty;
    public virtual int VersionNumber { get; protected set; }
    public virtual string Category { get; protected set; } = string.Empty;
    public virtual WorkflowBlockStatus Status { get; set; }
    public virtual string BodyJson { get; set; } = "{}";
    public virtual string? ChangeNote { get; set; }
    public virtual string CreatedBy { get; protected set; } = string.Empty;
    public virtual DateTimeOffset CreatedAt { get; protected set; }
    public virtual string? SubmittedBy { get; set; }
    public virtual DateTimeOffset? SubmittedAt { get; set; }
    public virtual string? PublishedBy { get; set; }
    public virtual DateTimeOffset? PublishedAt { get; set; }

    protected WorkflowActivityDefinition()
    {
    }

    public static WorkflowActivityDefinition Create(Guid id, string countryCode, string code, int versionNumber, string category, string bodyJson, string createdBy, DateTimeOffset now) => new()
    {
        Id = id,
        CountryCode = countryCode,
        Code = code,
        VersionNumber = versionNumber,
        Category = category,
        BodyJson = bodyJson,
        Status = WorkflowBlockStatus.Draft,
        CreatedBy = createdBy,
        CreatedAt = now,
    };
}
