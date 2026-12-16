using Vnti.Core.Domain.Enums;
namespace Vnti.Core.Domain.Entities;

/// <summary>
/// A run, or one of its branches, waiting for time to pass or for an event (ADR-007 timer and
/// waitForEvent steps). The scheduler fires due waits; a signal fires an event wait.
/// </summary>
public class WorkflowWait
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual Guid InstanceId { get; protected set; }
    public virtual Guid ApplicationId { get; protected set; }
    public virtual Guid? BranchId { get; protected set; }
    public virtual string StepId { get; protected set; } = string.Empty;
    public virtual WorkflowWaitKind Kind { get; protected set; }
    public virtual string? EventName { get; protected set; }
    public virtual DateTimeOffset? DueAt { get; protected set; }
    public virtual WorkflowWaitStatus Status { get; set; }
    public virtual string? ResolvedBy { get; set; }
    public virtual DateTimeOffset CreatedAt { get; protected set; }
    public virtual DateTimeOffset? ResolvedAt { get; set; }

    protected WorkflowWait()
    {
    }

    public static WorkflowWait Create(Guid id, Guid instanceId, Guid applicationId, Guid? branchId, string stepId, WorkflowWaitKind kind, string? eventName, DateTimeOffset? dueAt, DateTimeOffset now) => new()
    {
        Id = id,
        InstanceId = instanceId,
        ApplicationId = applicationId,
        BranchId = branchId,
        StepId = stepId,
        Kind = kind,
        EventName = eventName,
        DueAt = dueAt,
        Status = WorkflowWaitStatus.Open,
        CreatedAt = now,
    };
}
