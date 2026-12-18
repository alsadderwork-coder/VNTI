using Vnti.Core.Domain.Entities;
namespace Vnti.Core.Domain.Enums;

public enum EvidenceKind
{
    DocumentAuthenticity,
    ChipPassiveAuthentication,
    Liveness,
    FaceMatch,
    /// <summary>Duplicate-profile check (FR-ID-012). Since ADR-030 an exact identity lookup, no biometric search.</summary>
    Deduplication,

    /// <summary>The home country's provider established that the new passport belongs to the person who held the previous one (FR-ID-011, ADR-030).</summary>
    IdentityContinuity,

    /// <summary>Injection attack and deepfake detection, the provider's duty (FR-BIO-008).</summary>
    InjectionDetection,

    /// <summary>Fingerprint verification by the provider, where the provider and national law allow it (FR-BIO-002).</summary>
    FingerprintMatch,

    /// <summary>Iris verification by the provider, where the provider and national law allow it (FR-BIO-002).</summary>
    IrisMatch,

    /// <summary>ADR-061: the residency country's register confirmed a residence permit that has not expired.</summary>
    ResidencePermit,

    /// <summary>ADR-063 (walkthrough item 6): the name, date of birth and nationality typed by the traveller are the ones in the document's MRZ (chip DG1, or the printed MRZ).</summary>
    DocumentDataMatch,

    /// <summary>ADR-063 (walkthrough item 7): Active and/or Chip Authentication run by the home service; Passed means the chip is not a copy.</summary>
    ChipAuthenticity,
}
