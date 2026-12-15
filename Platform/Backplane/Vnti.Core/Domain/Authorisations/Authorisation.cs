namespace Vnti.Core.Domain.Authorisations;

public enum AuthorisationStatus
{
    Active,
    Suspended,
    Revoked,
    Expired,
    RequiresRelink,
}

/// <summary>
/// A granted authorisation, bound to one travel document (FR-CRE, SRS v1.2 one passport per
/// authorisation). Legal effect is the destination's (ADR-021).
/// </summary>
public class Authorisation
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

    /// <summary>Days added to each permitted stay by a destination-granted extension (FR-MOV-009).</summary>
    public virtual int StayExtensionDays { get; set; }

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

    /// <summary>ADR-034: granted to a first-time visitor; cleared when the border records their first entry.</summary>
    public virtual bool FirstVisit { get; set; }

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

/// <summary>Append-only status change of an authorisation (Token Status List source, FR-CRE status).</summary>
public class AuthorisationStatusEvent
{
    public virtual Guid Id { get; protected set; }
    public virtual Guid AuthorisationId { get; protected set; }
    public virtual AuthorisationStatus Status { get; protected set; }
    public virtual string Actor { get; protected set; } = string.Empty;
    public virtual string? Reason { get; protected set; }
    public virtual DateTimeOffset OccurredAt { get; protected set; }

    protected AuthorisationStatusEvent()
    {
    }

    public static AuthorisationStatusEvent Create(Guid id, Guid authorisationId, AuthorisationStatus status, string actor, string? reason, DateTimeOffset now) => new()
    {
        Id = id,
        AuthorisationId = authorisationId,
        Status = status,
        Actor = actor,
        Reason = reason,
        OccurredAt = now,
    };
}

/// <summary>
/// A registered relying party (carrier, border authority) allowed to check authorisations (FR-VER).
/// Authenticates with a signed client assertion; sees only its claim set.
/// </summary>
public class Verifier
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual string ClientId { get; protected set; } = string.Empty;
    public virtual string Name { get; set; } = string.Empty;
    public virtual string ClaimSet { get; set; } = string.Empty;
    public virtual string PublicJwk { get; set; } = string.Empty;
    public virtual bool Active { get; set; }
    public virtual DateTimeOffset CreatedAt { get; protected set; }

    protected Verifier()
    {
    }

    public static Verifier Create(Guid id, string clientId, string name, string claimSet, string publicJwk, DateTimeOffset now) => new()
    {
        Id = id,
        ClientId = clientId,
        Name = name,
        ClaimSet = claimSet,
        PublicJwk = publicJwk,
        Active = true,
        CreatedAt = now,
    };
}
