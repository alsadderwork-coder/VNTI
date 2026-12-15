namespace Vnti.Core.Domain.Exchange;

public enum CrossBorderDirection
{
    /// <summary>This country asked another country.</summary>
    Outgoing,

    /// <summary>Another country asked this country.</summary>
    Incoming,
}

public enum CrossBorderStatus
{
    Pending,
    Released,
    Refused,
    Undeliverable,

    /// <summary>An answer arrived but its attestation did not verify; nothing from it is shown.</summary>
    InvalidResponse,
}

/// <summary>
/// One cross-country data request as a node records it (FR-FED-003..006). The requesting node keeps
/// an Outgoing row linked to its application; the source node keeps an Incoming row under its own
/// subject id. Both record requester, purpose, legal basis, scope, decision and the signed answer.
/// </summary>
public class CrossBorderRequest
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual string CountryCode { get; protected set; } = string.Empty;
    public virtual Guid RequestId { get; protected set; }
    public virtual CrossBorderDirection Direction { get; protected set; }
    public virtual string CounterpartCountry { get; protected set; } = string.Empty;
    public virtual Guid? ApplicationId { get; protected set; }
    public virtual string ApplicationNumber { get; protected set; } = string.Empty;
    public virtual string SubjectId { get; protected set; } = string.Empty;
    public virtual string Purpose { get; protected set; } = string.Empty;
    public virtual string LegalBasis { get; protected set; } = string.Empty;

    /// <summary>Requested scopes, comma separated (values of DataAccessScopes).</summary>
    public virtual string Scope { get; protected set; } = string.Empty;
    public virtual string RequestedBy { get; protected set; } = string.Empty;
    public virtual DateTimeOffset RequestedAt { get; protected set; }
    public virtual CrossBorderStatus Status { get; set; }
    public virtual string? ReleasedScope { get; set; }
    public virtual string? DecidedBy { get; set; }
    public virtual string? DecisionNote { get; set; }
    public virtual DateTimeOffset? DecidedAt { get; set; }

    /// <summary>The source node's signed answer (JWS), kept as received or as sent.</summary>
    public virtual string? Attestation { get; set; }

    /// <summary>The traveller's home service that carries this exchange (ADR-031): outgoing requests go to it, incoming answers return to it.</summary>
    public virtual string RelayDeployment { get; set; } = string.Empty;
    public virtual DateTimeOffset CreatedAt { get; protected set; }

    protected CrossBorderRequest()
    {
    }

    public static CrossBorderRequest Create(
        Guid id,
        string countryCode,
        Guid requestId,
        CrossBorderDirection direction,
        string counterpartCountry,
        Guid? applicationId,
        string applicationNumber,
        string subjectId,
        string purpose,
        string legalBasis,
        IEnumerable<string> scope,
        string requestedBy,
        DateTimeOffset requestedAt,
        DateTimeOffset now) => new()
    {
        Id = id,
        CountryCode = countryCode,
        RequestId = requestId,
        Direction = direction,
        CounterpartCountry = counterpartCountry,
        ApplicationId = applicationId,
        ApplicationNumber = applicationNumber,
        SubjectId = subjectId,
        Purpose = purpose,
        LegalBasis = legalBasis,
        Scope = string.Join(',', scope),
        RequestedBy = requestedBy,
        RequestedAt = requestedAt,
        Status = CrossBorderStatus.Pending,
        CreatedAt = now,
    };
}

/// <summary>
/// The home's routing record for a cross-country request: who asked whom, about which traveller, why,
/// and the outcome. The home relays the signed answer but does not keep the released data.
/// </summary>
public class DataAccessRoute
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual Guid TravellerId { get; protected set; }
    public virtual string RequesterCountry { get; protected set; } = string.Empty;
    public virtual string SourceCountry { get; protected set; } = string.Empty;
    public virtual string Purpose { get; protected set; } = string.Empty;
    public virtual string LegalBasis { get; protected set; } = string.Empty;
    public virtual string Scope { get; protected set; } = string.Empty;
    public virtual string RequestedBy { get; protected set; } = string.Empty;
    public virtual DateTimeOffset ForwardedAt { get; protected set; }
    public virtual string? Outcome { get; set; }
    public virtual DateTimeOffset? RespondedAt { get; set; }

    protected DataAccessRoute()
    {
    }

    public static DataAccessRoute Create(Guid requestId, Guid travellerId, string requesterCountry, string sourceCountry, string purpose, string legalBasis, IEnumerable<string> scope, string requestedBy, DateTimeOffset now) => new()
    {
        Id = requestId,
        TravellerId = travellerId,
        RequesterCountry = requesterCountry,
        SourceCountry = sourceCountry,
        Purpose = purpose,
        LegalBasis = legalBasis,
        Scope = string.Join(',', scope),
        RequestedBy = requestedBy,
        ForwardedAt = now,
    };
}
