using Vnti.Core.Domain.Enums;
namespace Vnti.Core.Domain.Entities;

/// <summary>
/// A traveller's financial evidence held in the vault (FR-FIN-003, 004): an uploaded document or an
/// open-banking connection. The file is encrypted; extraction, validation issues and derived
/// assertions are kept so destinations receive only assertions, never the document.
/// </summary>
public class FinancialDocument : Vnti.Core.Domain.Common.IStoredDocument
{
    public virtual Guid Id { get; protected set; }
    public virtual Guid TravellerId { get; protected set; }
    public virtual string Method { get; protected set; } = string.Empty;
    public virtual string FileName { get; protected set; } = string.Empty;
    public virtual string MediaType { get; protected set; } = string.Empty;
    public virtual long SizeBytes { get; protected set; }

    /// <summary>SHA-256 of the file, hex; used to detect the same file on several profiles (FR-FIN-011).</summary>
    public virtual string ContentHash { get; protected set; } = string.Empty;
    public virtual string? ContentProtected { get; set; }

    /// <summary>ADR-058: object key of the encrypted content in the country's bucket, when object storage is on.</summary>
    public virtual string? ContentKey { get; set; }
    public virtual FinancialDocumentStatus Status { get; set; }
    public virtual string Provider { get; set; } = string.Empty;
    public virtual string? DocumentClass { get; set; }
    public virtual string? ExtractionProtected { get; set; }
    public virtual string? IssuesJson { get; set; }
    public virtual string? AssertionsProtected { get; set; }
    public virtual DateTimeOffset UploadedAt { get; protected set; }
    public virtual DateTimeOffset? AnalysedAt { get; set; }

    protected FinancialDocument()
    {
    }

    public static FinancialDocument Create(Guid id, Guid travellerId, string method, string fileName, string mediaType, long sizeBytes, string contentHash, DateTimeOffset now) => new()
    {
        Id = id,
        TravellerId = travellerId,
        Method = method,
        FileName = fileName,
        MediaType = mediaType,
        SizeBytes = sizeBytes,
        ContentHash = contentHash,
        Status = FinancialDocumentStatus.Failed,
        UploadedAt = now,
    };
}
