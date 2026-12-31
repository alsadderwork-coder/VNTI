using Vnti.Core.Domain.Enums;
namespace Vnti.Core.Domain.Entities;

/// <summary>A human task in the officer queue (ADR-007 humanTask step).</summary>
public class ReviewTask
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual Guid ApplicationId { get; protected set; }
    public virtual Guid InstanceId { get; protected set; }
    public virtual string StepId { get; protected set; } = string.Empty;
    public virtual string RequiredRole { get; protected set; } = string.Empty;
    public virtual ReviewTaskStatus Status { get; set; }
    public virtual string? ClaimedBy { get; set; }

    /// <summary>OP item 7: when the claim was taken and when its holder last worked on the case; idle claims are released by the job.</summary>
    public virtual DateTimeOffset? ClaimedAt { get; set; }

    public virtual DateTimeOffset? LastActivityAt { get; set; }

    /// <summary>ADR-092: claimed by opening the case and nothing done on it yet; opening another case then lets go of it.</summary>
    public virtual bool OpenedOnly { get; set; }
    public virtual DateTimeOffset CreatedAt { get; protected set; }
    public virtual DateTimeOffset? CompletedAt { get; set; }

    /// <summary>ADR-038 C6: when the task should be decided, from the step's dueHours; null when the step sets none.</summary>
    public virtual DateTimeOffset? DueAt { get; set; }

    protected ReviewTask()
    {
    }

    public static ReviewTask Create(Guid id, Guid applicationId, Guid instanceId, string stepId, string requiredRole, DateTimeOffset now) => new()
    {
        Id = id,
        ApplicationId = applicationId,
        InstanceId = instanceId,
        StepId = stepId,
        RequiredRole = requiredRole,
        Status = ReviewTaskStatus.Open,
        CreatedAt = now,
    };
}
