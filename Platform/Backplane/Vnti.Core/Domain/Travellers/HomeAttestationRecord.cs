namespace Vnti.Core.Domain.Travellers;

public enum HomeAttestationRecordStatus
{
    Requested,
    Issued,
    Refused,
    Revoked,
}

/// <summary>
/// The traveller's request to their home country for an attestation, and the signed result (ADR-028). Bound
/// to the passport it was asked for; a passport change means asking again.
/// </summary>
public class HomeAttestationRecord
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual Guid TravellerId { get; protected set; }
    public virtual Guid DocumentId { get; protected set; }
    public virtual string HomeCountry { get; protected set; } = string.Empty;
    public virtual HomeAttestationRecordStatus Status { get; set; }
    public virtual DateTimeOffset RequestedAt { get; protected set; }
    public virtual DateTimeOffset? DecidedAt { get; set; }
    public virtual string? Reason { get; set; }
    public virtual string? Attestation { get; set; }
    public virtual DateTimeOffset? ExpiresAt { get; set; }

    protected HomeAttestationRecord()
    {
    }

    public static HomeAttestationRecord Create(Guid id, Guid travellerId, Guid documentId, string homeCountry, DateTimeOffset now) => new()
    {
        Id = id,
        TravellerId = travellerId,
        DocumentId = documentId,
        HomeCountry = homeCountry,
        Status = HomeAttestationRecordStatus.Requested,
        RequestedAt = now,
    };
}
