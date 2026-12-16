namespace Vnti.Core.Domain.Enums;

public enum WorkflowStatus
{
    Running,
    WaitingExternal,
    WaitingHuman,
    Completed,
    Failed,

    /// <summary>Stopped by a supervisor with a reason (ADR-045); the case goes to manual review, never to an automatic refusal.</summary>
    Terminated,
}
