using Vnti.Core.Domain.Enums;
namespace Vnti.Core.Domain.Entities;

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

    /// <summary>OP item 18: when the provider's response target falls due (set by the provider, told to the requester).</summary>
    public virtual DateTimeOffset? DueAt { get; set; }

    /// <summary>OP item 19: optional free text asked for, and shared with the answer (part of the signed answer).</summary>
    public virtual string? ExtraRequested { get; set; }
    public virtual string? ExtraShared { get; set; }

    /// <summary>OP item 19, provider side: the subject ids of this country's own cases that matched the person; empty = no record.</summary>
    public virtual string? MatchedSubjects { get; set; }

    /// <summary>O38: the clarification exchange, as JSON (list of who asked or answered, the text and when), or null.</summary>
    public virtual string? ClarificationsJson { get; set; }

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
