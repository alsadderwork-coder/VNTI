using Vnti.Core.Domain.Enums;
namespace Vnti.Core.Domain.Entities;

/// <summary>
/// A Country Signing CA certificate in the home service trust store (FR-ID-016), supplied by a participating
/// government or taken from ICAO PKD or Master List material. Records its source, who imported
/// it and who activated it; the latest CRL verified against it is kept with the revoked serial numbers.
/// </summary>
public class TrustAnchor
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual string IssuingCountry { get; protected set; } = string.Empty;
    public virtual string Subject { get; protected set; } = string.Empty;
    public virtual string Thumbprint { get; protected set; } = string.Empty;
    public virtual string Certificate { get; protected set; } = string.Empty;
    public virtual DateTimeOffset NotBefore { get; protected set; }
    public virtual DateTimeOffset NotAfter { get; protected set; }
    public virtual string Source { get; protected set; } = string.Empty;
    public virtual TrustAnchorStatus Status { get; set; }
    public virtual string ImportedBy { get; protected set; } = string.Empty;
    public virtual DateTimeOffset ImportedAt { get; protected set; }
    public virtual string? ApprovedBy { get; set; }
    public virtual DateTimeOffset? ApprovedAt { get; set; }
    public virtual string? WithdrawnBy { get; set; }
    public virtual DateTimeOffset? WithdrawnAt { get; set; }
    public virtual string? Crl { get; set; }
    public virtual DateTimeOffset? CrlThisUpdate { get; set; }
    public virtual DateTimeOffset? CrlNextUpdate { get; set; }

    /// <summary>Revoked Document Signer serial numbers from the CRL, upper-case hex, comma separated.</summary>
    public virtual string? RevokedSerials { get; set; }
    public virtual string? CrlImportedBy { get; set; }
    public virtual DateTimeOffset? CrlImportedAt { get; set; }

    protected TrustAnchor()
    {
    }

    public static TrustAnchor Create(Guid id, string issuingCountry, string subject, string thumbprint, string certificate, DateTimeOffset notBefore, DateTimeOffset notAfter, string source, string importedBy, DateTimeOffset now) => new()
    {
        Id = id,
        IssuingCountry = issuingCountry,
        Subject = subject,
        Thumbprint = thumbprint,
        Certificate = certificate,
        NotBefore = notBefore,
        NotAfter = notAfter,
        Source = source,
        Status = TrustAnchorStatus.PendingApproval,
        ImportedBy = importedBy,
        ImportedAt = now,
    };

    /// <summary>From now on Passive Authentication uses it (ADR-097).</summary>
    public virtual void Activate(string actor, DateTimeOffset now)
    {
        Status = TrustAnchorStatus.Active;
        ApprovedBy = actor;
        ApprovedAt = now;
    }
}
