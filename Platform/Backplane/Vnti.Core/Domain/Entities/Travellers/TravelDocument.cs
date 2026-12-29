using Vnti.Core.Domain.Enums;
namespace Vnti.Core.Domain.Entities;

/// <summary>
/// A travel document of the traveller. The number is stored encrypted plus a keyed HMAC for exact
/// matching (10.2); replacement creates a new record and supersedes the old one (FR-ID-010).
/// </summary>
public class TravelDocument
{
    public virtual Guid Id { get; protected set; }
    public virtual Guid TravellerId { get; protected set; }
    public virtual string DocumentType { get; protected set; } = string.Empty;
    public virtual string IssuingCountry { get; set; } = string.Empty;
    public virtual string NumberProtected { get; set; } = string.Empty;
    public virtual string NumberLookup { get; set; } = string.Empty;
    public virtual DateOnly ExpiresOn { get; set; }
    public virtual DocumentStatus Status { get; set; }
    public virtual ChipStatus ChipStatus { get; set; }
    /// <summary>ADR-079: the traveller said this passport has no chip. An officer checks a picture of its page instead.</summary>
    public virtual bool WithoutChip { get; set; }

    /// <summary>ADR-083: the passport has a chip, but the traveller's phone could not read it. Set together with <see cref="WithoutChip"/>: the same officer check applies.</summary>
    public virtual bool ChipUnreadable { get; set; }
    public virtual Guid? SupersededBy { get; set; }
    public virtual DateTimeOffset AddedAt { get; protected set; }

    /// <summary>Document Security Object read from the chip (FR-ID-015), base64 DER. Holds hashes and the Document Signer certificate only.</summary>
    public virtual string? ChipSod { get; set; }

    /// <summary>DG1 (MRZ) read from the chip, encrypted. DG2 (face image) is not kept after verification and deduplication.</summary>
    public virtual string? ChipDg1Protected { get; set; }

    /// <summary>SHA-256 thumbprint of the CSCA the Document Signer chained to, when Passive Authentication passed.</summary>
    public virtual string? ChipCscaThumbprint { get; set; }

    public virtual string? ChipDetail { get; set; }
    public virtual DateTimeOffset? ChipCheckedAt { get; set; }

    protected TravelDocument()
    {
    }

    public static TravelDocument Create(Guid id, Guid travellerId, string documentType, string issuingCountry, string numberProtected, string numberLookup, DateOnly expiresOn, DateTimeOffset now) => new()
    {
        Id = id,
        TravellerId = travellerId,
        DocumentType = documentType,
        IssuingCountry = issuingCountry,
        NumberProtected = numberProtected,
        NumberLookup = numberLookup,
        ExpiresOn = expiresOn,
        Status = DocumentStatus.Active,
        ChipStatus = ChipStatus.NotPresent,
        AddedAt = now,
    };
}
