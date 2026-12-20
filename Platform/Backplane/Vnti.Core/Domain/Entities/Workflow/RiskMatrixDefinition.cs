using Vnti.Core.Domain.Enums;
namespace Vnti.Core.Domain.Entities;

/// <summary>
/// ADR-069: one version of a named risk matrix of this country's library (as AMAN's risk matrices). Drafts change, a
/// second supervisor publishes, a published version never changes; a service version copies the published matrix
/// into the risk assessment steps that name it when it is submitted.
/// </summary>
public class RiskMatrixDefinition
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual string CountryCode { get; protected set; } = string.Empty;
    public virtual string Code { get; protected set; } = string.Empty;
    public virtual int VersionNumber { get; protected set; }
    public virtual WorkflowBlockStatus Status { get; set; }
    public virtual string NameJson { get; set; } = "{}";
    public virtual string? Description { get; set; }
    public virtual string MatrixJson { get; set; } = "{}";
    public virtual string? ChangeNote { get; set; }
    public virtual string CreatedBy { get; protected set; } = string.Empty;
    public virtual DateTimeOffset CreatedAt { get; protected set; }
    public virtual string? SubmittedBy { get; set; }
    public virtual DateTimeOffset? SubmittedAt { get; set; }
    public virtual string? PublishedBy { get; set; }
    public virtual DateTimeOffset? PublishedAt { get; set; }

    protected RiskMatrixDefinition()
    {
    }

    public static RiskMatrixDefinition Create(Guid id, string countryCode, string code, int versionNumber, string nameJson, string? description, string matrixJson, string createdBy, DateTimeOffset now) => new()
    {
        Id = id,
        CountryCode = countryCode,
        Code = code,
        VersionNumber = versionNumber,
        NameJson = nameJson,
        Description = description,
        MatrixJson = matrixJson,
        Status = WorkflowBlockStatus.Draft,
        CreatedBy = createdBy,
        CreatedAt = now,
    };
}
