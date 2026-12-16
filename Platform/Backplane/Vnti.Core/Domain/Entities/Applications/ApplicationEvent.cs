using Vnti.Core.Domain.Enums;
namespace Vnti.Core.Domain.Entities;

/// <summary>Append-only status history of an application (FR-AUD, explainability).</summary>
public class ApplicationEvent
{
    public virtual Guid Id { get; protected set; }
    public virtual Guid ApplicationId { get; protected set; }
    public virtual ApplicationStatus? FromStatus { get; protected set; }
    public virtual ApplicationStatus ToStatus { get; protected set; }
    public virtual string Actor { get; protected set; } = string.Empty;
    public virtual string? Reason { get; protected set; }
    public virtual DateTimeOffset OccurredAt { get; protected set; }

    protected ApplicationEvent()
    {
    }

    public static ApplicationEvent Create(Guid id, Guid applicationId, ApplicationStatus? from, ApplicationStatus to, string actor, string? reason, DateTimeOffset now) => new()
    {
        Id = id,
        ApplicationId = applicationId,
        FromStatus = from,
        ToStatus = to,
        Actor = actor,
        Reason = reason,
        OccurredAt = now,
    };
}
