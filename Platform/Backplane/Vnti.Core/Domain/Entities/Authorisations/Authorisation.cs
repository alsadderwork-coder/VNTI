using Vnti.Core.Domain.Contracts;
using Vnti.Core.Domain.Enums;
namespace Vnti.Core.Domain.Entities;

/// <summary>
/// A granted authorisation, bound to one travel document (FR-CRE, SRS v1.2 one passport per
/// authorisation). Legal effect is the destination's (ADR-021).
/// </summary>
public class Authorisation : ISearchable
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual string CountryCode { get; protected set; } = string.Empty;
    public virtual Guid ApplicationId { get; protected set; }
    public virtual string AuthorisationNumber { get; protected set; } = string.Empty;
    public virtual string SubjectId { get; protected set; } = string.Empty;
    public virtual string ProductCode { get; protected set; } = string.Empty;
    public virtual string DocumentNumberLookup { get; set; } = string.Empty;
    public virtual string DocumentIssuingCountry { get; set; } = string.Empty;
    public virtual DateTimeOffset ValidFrom { get; protected set; }
    public virtual DateTimeOffset ValidUntil { get; set; }
    public virtual AuthorisationStatus Status { get; set; }
    public virtual string CredentialJws { get; set; } = string.Empty;
    public virtual DateTimeOffset IssuedAt { get; set; }

    /// <summary>Position in the node's Token Status List (ADR-026); assigned once at issue, never reused.</summary>
    public virtual int? StatusListIndex { get; set; }

    /// <summary>The product grants fast-track lanes on entry and exit (ADR-028). Admission stays the border's decision.</summary>
    public virtual bool FastTrack { get; set; }

    /// <summary>The bound document number, field-encrypted, for wallet issuance after a re-link (ADR-026).</summary>
    public virtual string? DocumentNumberProtected { get; set; }

    /// <summary>Increases with every change the national border system must receive (FR-INT-002).</summary>
    public virtual int BorderRevision { get; set; }

    /// <summary>The revision the border system has acknowledged; null until the first write-back succeeds.</summary>
    public virtual int? BorderSyncedRevision { get; set; }
    public virtual DateTimeOffset? BorderSyncedAt { get; set; }
    public virtual string? BorderReference { get; set; }

    /// <summary>When the next write-back attempt is due; null when the border system is up to date.</summary>
    public virtual DateTimeOffset? BorderSyncDueAt { get; set; }
    public virtual int BorderSyncAttempts { get; set; }
    public virtual string? BorderSyncError { get; set; }

    /// <summary>The travel document type the authorisation is bound to: passport or national identity card (ADR-033 R1).</summary>
    public virtual string DocumentType { get; set; } = Services.Identity.DocumentTypes.Passport;

    /// <summary>False for a lane enrolment: lane entitlement only, no permission to travel (ADR-033 R4).</summary>
    public virtual bool VisaEffect { get; set; } = true;

    /// <summary>
    /// ADR-061 decision 8 (was ADR-034's first-visit mark): granted to a traveller who is partially verified for this
    /// country; cleared when the border records their first entry, which confirms the person in person.
    /// </summary>
    public virtual bool PartiallyVerified { get; set; }

    /// <summary>Entries the authorisation allows (ADR-040), copied from the product at grant; null for multiple entries.</summary>
    public virtual int? MaxEntries { get; set; }

    /// <summary>The product is linked to the destination's national ETA or eVisa system (ADR-033 R2).</summary>
    public virtual bool NationalLinked { get; set; }

    /// <summary>The national system's reference; null until registration succeeded. Its record is the legal authorisation.</summary>
    public virtual string? NationalReference { get; set; }

    /// <summary>Increases with every change the national system must receive; same retry model as the border write-back.</summary>
    public virtual int NationalRevision { get; set; }
    public virtual int? NationalSyncedRevision { get; set; }
    public virtual DateTimeOffset? NationalSyncedAt { get; set; }
    public virtual DateTimeOffset? NationalSyncDueAt { get; set; }
    public virtual int NationalSyncAttempts { get; set; }
    public virtual string? NationalSyncError { get; set; }

    /// <summary>OP item 22: the country lookup code of the reason for the latest suspend, revoke or reinstate.</summary>
    public virtual string? StatusReasonCode { get; set; }

    /// <summary>OP item 22: the officer's optional note on the latest status change (staff only).</summary>
    public virtual string? StatusNote { get; set; }

    /// <summary>OP item 23: when a suspension ends by itself (start of the day after the chosen local day); null for open-ended.</summary>
    public virtual DateTimeOffset? SuspendedUntil { get; set; }

    /// <summary>
    /// ADR-094: what somebody asked for that waits for a supervisor (a <c>StatusReason</c> action: suspend, reinstate or
    /// revoke), by whom, why, and until when a suspension should last; all null when nothing waits.
    /// </summary>
    public virtual string? PendingAction { get; set; }
    public virtual string? PendingBy { get; set; }
    public virtual DateTimeOffset? PendingAt { get; set; }
    public virtual string? PendingReasonCode { get; set; }
    public virtual string? PendingNote { get; set; }
    public virtual DateTimeOffset? PendingUntil { get; set; }

    protected Authorisation()
    {
    }

    public static Authorisation Create(Guid id, string countryCode, Guid applicationId, string authorisationNumber, string subjectId, string productCode, string documentNumberLookup, string documentIssuingCountry, DateTimeOffset validFrom, DateTimeOffset validUntil, DateTimeOffset now) => new()
    {
        Id = id,
        CountryCode = countryCode,
        ApplicationId = applicationId,
        AuthorisationNumber = authorisationNumber,
        SubjectId = subjectId,
        ProductCode = productCode,
        DocumentNumberLookup = documentNumberLookup,
        DocumentIssuingCountry = documentIssuingCountry,
        ValidFrom = validFrom,
        ValidUntil = validUntil,
        Status = AuthorisationStatus.Active,
        IssuedAt = now,
    };
}
