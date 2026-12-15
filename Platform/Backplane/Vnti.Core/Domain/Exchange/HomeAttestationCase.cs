namespace Vnti.Core.Domain.Exchange;

public enum HomeAttestationStatus
{
    Pending,
    Issued,
    Refused,
    Revoked,
}

/// <summary>
/// A citizen's request to this country, as their home country, for an attestation (ADR-028). The node holds
/// only what the traveller consented to send for this purpose, under its own subject id. The issued
/// attestation is signed with the node's federation key and is evidence for destinations, never an approval.
/// </summary>
public class HomeAttestationCase
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual string CountryCode { get; protected set; } = string.Empty;

    /// <summary>The Home's request id; one case per request.</summary>
    public virtual Guid RequestId { get; protected set; }
    public virtual string SubjectId { get; protected set; } = string.Empty;

    /// <summary>The request data (applicant, document, evidence summaries), encrypted.</summary>
    public virtual string RequestProtected { get; protected set; } = string.Empty;
    public virtual string ApplicantNameProtected { get; protected set; } = string.Empty;
    public virtual string Nationality { get; protected set; } = string.Empty;
    public virtual HomeAttestationStatus Status { get; set; }
    public virtual DateTimeOffset ReceivedAt { get; protected set; }
    public virtual string? DecidedBy { get; set; }
    public virtual string? Reason { get; set; }
    public virtual DateTimeOffset? DecidedAt { get; set; }
    public virtual Guid? AttestationId { get; set; }
    public virtual string? Attestation { get; set; }
    public virtual DateTimeOffset? ExpiresAt { get; set; }

    protected HomeAttestationCase()
    {
    }

    /// <summary>The traveller home service that sent the request; results go back to it (ADR-031).</summary>
    public virtual string HomeDeployment { get; set; } = string.Empty;

    public static HomeAttestationCase Create(Guid id, string countryCode, Guid requestId, string subjectId, string requestProtected, string applicantNameProtected, string nationality, DateTimeOffset now) => new()
    {
        Id = id,
        CountryCode = countryCode,
        RequestId = requestId,
        SubjectId = subjectId,
        RequestProtected = requestProtected,
        ApplicantNameProtected = applicantNameProtected,
        Nationality = nationality,
        Status = HomeAttestationStatus.Pending,
        ReceivedAt = now,
    };
}
