namespace Vnti.Core.Domain.Entities;

/// <summary>Append-only execution history: which step ran, with what outcome (FR-WF history).</summary>
public class WorkflowStepLog
{
    public virtual Guid Id { get; protected set; }
    public virtual Guid InstanceId { get; protected set; }
    public virtual string StepId { get; protected set; } = string.Empty;
    public virtual string StepType { get; protected set; } = string.Empty;
    public virtual string Outcome { get; protected set; } = string.Empty;
    public virtual string? Detail { get; protected set; }
    public virtual DateTimeOffset OccurredAt { get; protected set; }

    protected WorkflowStepLog()
    {
    }

    public static WorkflowStepLog Create(Guid id, Guid instanceId, string stepId, string stepType, string outcome, string? detail, DateTimeOffset now) => new()
    {
        Id = id,
        InstanceId = instanceId,
        StepId = stepId,
        StepType = stepType,
        Outcome = outcome,
        Detail = detail,
        OccurredAt = now,
    };
}
