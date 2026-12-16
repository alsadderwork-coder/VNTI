namespace Vnti.Core.Domain.Enums;

public enum WorkflowStatus
{
    Running,
    WaitingExternal,
    WaitingHuman,
    Completed,
    Failed,
}
