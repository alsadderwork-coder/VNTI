namespace Vnti.Core.Domain.Attachments;

/// <summary>
/// A document a traveller uploaded for one destination's service (ADR-040), held encrypted in the home vault.
/// It is bound to the application it was sent with; an unbound upload expires after a week.
/// </summary>
public class TravellerAttachment
{
    public virtual Guid Id { get; protected set; }
    public virtual Guid TravellerId { get; protected set; }
    public virtual string Destination { get; protected set; } = string.Empty;
    public virtual string ProductCode { get; protected set; } = string.Empty;
    public virtual string RequirementCode { get; protected set; } = string.Empty;
    public virtual string FileName { get; protected set; } = string.Empty;
    public virtual string MediaType { get; protected set; } = string.Empty;
    public virtual int SizeBytes { get; protected set; }

    /// <summary>SHA-256 of the file, hex.</summary>
    public virtual string Sha256 { get; protected set; } = string.Empty;
    public virtual string? ContentProtected { get; set; }

    /// <summary>The application (home draft) the file was sent with; null until submission.</summary>
    public virtual Guid? DraftId { get; set; }
    public virtual DateTimeOffset UploadedAt { get; protected set; }
    public virtual DateTimeOffset? SentAt { get; set; }

    /// <summary>O14: the scanner's verdict (<c>clean</c>, <c>notScanned</c>, <c>unavailable</c>) and engine; infected files are never stored.</summary>
    public virtual string? ScanVerdict { get; set; }
    public virtual string? ScanEngine { get; set; }

    protected TravellerAttachment()
    {
    }

    public static TravellerAttachment Create(Guid id, Guid travellerId, string destination, string productCode, string requirementCode, string fileName, string mediaType, int sizeBytes, string sha256, DateTimeOffset now) => new()
    {
        Id = id,
        TravellerId = travellerId,
        Destination = destination,
        ProductCode = productCode,
        RequirementCode = requirementCode,
        FileName = fileName,
        MediaType = mediaType,
        SizeBytes = sizeBytes,
        Sha256 = sha256,
        UploadedAt = now,
    };
}

/// <summary>A document received with an application (ADR-040), encrypted with the node's field key, apart from the package.</summary>
public class CaseAttachment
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
