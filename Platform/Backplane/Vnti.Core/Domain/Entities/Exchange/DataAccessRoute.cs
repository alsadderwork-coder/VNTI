namespace Vnti.Core.Domain.Entities;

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
