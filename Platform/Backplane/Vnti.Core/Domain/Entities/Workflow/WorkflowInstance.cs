using Vnti.Core.Domain.Enums;
namespace Vnti.Core.Domain.Entities;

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

    /// <summary>ADR-049 decision 6: the nationality workflow the case runs; null for the product's default workflow.</summary>
    public virtual string? Variant { get; set; }

    /// <summary>OP item 11: the country's screening workflow followed by the service's workflow, copied at receipt (JSON); null when none was set.</summary>
    public virtual string? WorkflowJson { get; set; }

    /// <summary>ADR-092: an officer asked for the checks to run again. The run then ends at an officer, never at an automatic decision.</summary>
    public virtual bool ChecksAgain { get; set; }

    /// <summary>ADR-093: the workflow of the trip being checked, copied from Country settings when it started (JSON); null: the trip path of the case's own workflow.</summary>
    public virtual string? TripWorkflowJson { get; set; }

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
