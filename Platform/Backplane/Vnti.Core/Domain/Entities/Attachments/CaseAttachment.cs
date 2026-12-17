namespace Vnti.Core.Domain.Entities;

/// <summary>A document received with an application (ADR-040), encrypted with the node's field key, apart from the package.</summary>
public class CaseAttachment : Vnti.Core.Domain.Common.IStoredDocument
{
    public virtual Guid Id { get; protected set; }
    public virtual Guid ApplicationId { get; protected set; }
    public virtual string RequirementCode { get; protected set; } = string.Empty;
    public virtual string FileName { get; protected set; } = string.Empty;
    public virtual string MediaType { get; protected set; } = string.Empty;
    public virtual int SizeBytes { get; protected set; }
    public virtual string Sha256 { get; protected set; } = string.Empty;

    /// <summary>Null once retention removed the case content (FR-AUD-004).</summary>
    public virtual string? ContentProtected { get; set; }

    /// <summary>ADR-058: object key of the encrypted content in the country's bucket, when object storage is on.</summary>
    public virtual string? ContentKey { get; set; }
    public virtual DateTimeOffset ReceivedAt { get; protected set; }

    protected CaseAttachment()
    {
    }

    public static CaseAttachment Create(Guid id, Guid applicationId, string requirementCode, string fileName, string mediaType, int sizeBytes, string sha256, DateTimeOffset now) => new()
    {
        Id = id,
        ApplicationId = applicationId,
        RequirementCode = requirementCode,
        FileName = fileName,
        MediaType = mediaType,
        SizeBytes = sizeBytes,
        Sha256 = sha256,
        ReceivedAt = now,
    };
}
