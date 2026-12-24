using Vnti.Core.Domain.Enums;
namespace Vnti.Core.Domain.Entities;

/// <summary>Immutable evidence with provenance (ADR-005). Confidence is kept separate from the outcome.</summary>
public class EvidenceRecord
{
    public virtual Guid Id { get; protected set; }
    public virtual Guid TravellerId { get; protected set; }
    public virtual Guid? DocumentId { get; protected set; }
    public virtual EvidenceKind Kind { get; protected set; }
    public virtual EvidenceOutcome Outcome { get; protected set; }
    public virtual decimal? Confidence { get; protected set; }
    public virtual string Provider { get; protected set; } = string.Empty;
    public virtual string ProviderReference { get; protected set; } = string.Empty;
    public virtual DateTimeOffset ObservedAt { get; protected set; }
    public virtual DateTimeOffset? ValidUntil { get; protected set; }

    /// <summary>Biometric modality (face, fingerprint, iris) where the evidence is biometric (FR-BIO-004).</summary>
    public virtual string? Modality { get; set; }

    /// <summary>Method, for example passive or active liveness, 1:1 match against the chip image.</summary>
    public virtual string? Method { get; set; }

    /// <summary>Capture quality reported by the provider, 0 to 1.</summary>
    public virtual decimal? Quality { get; set; }

    /// <summary>Where the provider processed the data, from its registration (FR-KYC-007).</summary>
    public virtual string? ProcessingLocation { get; set; }

    /// <summary>The provider's declared assurance level for this kind of check (FR-KYC-007).</summary>
    public virtual int? AssuranceLevel { get; set; }

    /// <summary>The member country whose provider ran the check (ADR-030/031).</summary>
    public virtual string? VettingCountry { get; set; }

    /// <summary>"home" or "visited" (VettingBases).</summary>
    public virtual string? VettingBasis { get; set; }

    /// <summary>Why the check did not pass (EvidenceReasons); null when it passed or no reason was given.</summary>
    public virtual string? ReasonCode { get; set; }

    protected EvidenceRecord()
    {
    }

    public static EvidenceRecord Create(Guid id, Guid travellerId, Guid? documentId, EvidenceKind kind, EvidenceOutcome outcome, decimal? confidence, string provider, string providerReference, DateTimeOffset observedAt, DateTimeOffset? validUntil) => new()
    {
        Id = id,
        TravellerId = travellerId,
        DocumentId = documentId,
        Kind = kind,
        Outcome = outcome,
        Confidence = confidence,
        Provider = provider,
        ProviderReference = providerReference,
        ObservedAt = observedAt,
        ValidUntil = validUntil,
    };
}
