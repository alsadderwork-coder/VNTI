using Vnti.Core.Domain.Enums;
namespace Vnti.Core.Domain.Entities;

/// <summary>
/// One branch of a parallel step (ADR-007): its own position in the definition. The instance moves to
/// the join once every branch of the parallel step is Completed.
/// </summary>
public class WorkflowBranch
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual Guid InstanceId { get; protected set; }
    public virtual string ParallelStepId { get; protected set; } = string.Empty;
    public virtual string StartStepId { get; protected set; } = string.Empty;
    public virtual string CurrentStepId { get; set; } = string.Empty;
    public virtual WorkflowBranchStatus Status { get; set; }
    public virtual DateTimeOffset UpdatedAt { get; set; }

    protected WorkflowBranch()
    {
    }

    public static WorkflowBranch Create(Guid id, Guid instanceId, string parallelStepId, string startStepId, DateTimeOffset now) => new()
    {
        Id = id,
        InstanceId = instanceId,
        ParallelStepId = parallelStepId,
        StartStepId = startStepId,
        CurrentStepId = startStepId,
        Status = WorkflowBranchStatus.Running,
        UpdatedAt = now,
    };
}
