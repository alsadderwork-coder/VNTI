namespace Vnti.Core.Domain.Workflow;

public enum WorkflowStatus
{
    Running,
    WaitingExternal,
    WaitingHuman,
    Completed,
    Failed,
}

/// <summary>
/// One run of a pinned workflow definition for one application (ADR-007). The definition is read
/// from the pinned product version, so a later product version never changes a running case.
/// </summary>
public class WorkflowInstance
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual Guid ApplicationId { get; protected set; }
    public virtual Guid ProductVersionId { get; protected set; }
    public virtual string CurrentStepId { get; set; } = string.Empty;
    public virtual WorkflowStatus Status { get; set; }
    public virtual DateTimeOffset StartedAt { get; protected set; }
    public virtual DateTimeOffset UpdatedAt { get; set; }

    protected WorkflowInstance()
    {
    }

    public static WorkflowInstance Create(Guid id, Guid applicationId, Guid productVersionId, string firstStepId, DateTimeOffset now) => new()
    {
        Id = id,
        ApplicationId = applicationId,
        ProductVersionId = productVersionId,
        CurrentStepId = firstStepId,
        Status = WorkflowStatus.Running,
        StartedAt = now,
        UpdatedAt = now,
    };
}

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

public enum ReviewTaskStatus
{
    Open,
    Claimed,
    Completed,
}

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
    public virtual DateTimeOffset CreatedAt { get; protected set; }
    public virtual DateTimeOffset? CompletedAt { get; set; }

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
