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

    /// <summary>ADR-038: facts set during the run (HTTP step results), as a JSON object of strings. Case facts are read from the case itself.</summary>
    public virtual string? FactsJson { get; set; }

    /// <summary>ADR-041: the pre-travel check the run was reopened for; null for the application's own run.</summary>
    public virtual Guid? TripCheckId { get; set; }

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

public enum WorkflowBranchStatus
{
    Running,
    Waiting,
    Completed,
}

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

public enum WorkflowWaitKind
{
    Timer,
    Event,
}

public enum WorkflowWaitStatus
{
    Open,
    Fired,
    TimedOut,
    Cancelled,
}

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
