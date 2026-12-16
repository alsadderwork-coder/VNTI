using Vnti.Core.Domain.Enums;
namespace Vnti.Core.Domain.Entities;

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
