namespace Vnti.Core.Domain.Workflow;

public enum WorkflowBlockStatus
{
    Draft,
    AwaitingApproval,
    Published,
    Retired,
}

/// <summary>
/// A reusable chain of workflow steps of this country (ADR-038 C7). Versioned like a product: drafts change, a
/// second supervisor approves publication, and a published version never changes. Product versions copy the
/// published steps in when they are submitted, so a later block version never changes an approved product.
/// </summary>
public class WorkflowBlock
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual string CountryCode { get; protected set; } = string.Empty;
    public virtual string Code { get; protected set; } = string.Empty;
    public virtual int VersionNumber { get; protected set; }
    public virtual string Name { get; set; } = string.Empty;
    public virtual string? Description { get; set; }
    public virtual WorkflowBlockStatus Status { get; set; }
    public virtual string StepsJson { get; set; } = "[]";
    public virtual string? ChangeNote { get; set; }
    public virtual string CreatedBy { get; protected set; } = string.Empty;
    public virtual DateTimeOffset CreatedAt { get; protected set; }
    public virtual string? SubmittedBy { get; set; }
    public virtual DateTimeOffset? SubmittedAt { get; set; }
    public virtual string? PublishedBy { get; set; }
    public virtual DateTimeOffset? PublishedAt { get; set; }

    protected WorkflowBlock()
    {
    }

    public static WorkflowBlock Create(Guid id, string countryCode, string code, int versionNumber, string name, string? description, string stepsJson, string createdBy, DateTimeOffset now) => new()
    {
        Id = id,
        CountryCode = countryCode,
        Code = code,
        VersionNumber = versionNumber,
        Name = name,
        Description = description,
        StepsJson = stepsJson,
        Status = WorkflowBlockStatus.Draft,
        CreatedBy = createdBy,
        CreatedAt = now,
    };
}
