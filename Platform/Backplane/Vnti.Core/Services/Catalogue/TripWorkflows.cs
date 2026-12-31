using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Common;

namespace Vnti.Core.Services.Catalogue;

/// <summary>ADR-093: the workflow every trip runs, made from a published block chosen in Country settings.</summary>
public static class TripWorkflows
{
    /// <summary>Id prefix of the trip workflow's steps in a run's history.</summary>
    public const string StepPrefix = "trip";
    private const string EndStep = "trip-end";

    /// <summary>Why a block cannot be the trip workflow: a pre-travel check never decides, charges or issues (ADR-041 decision 3).</summary>
    public static IReadOnlyList<string> Problems(IReadOnlyList<WorkflowStep> steps)
    {
        ArgumentNullException.ThrowIfNull(steps);
        return [.. WorkflowBlocks.Validate(steps), .. steps.Where(s => WorkflowActivities.ForbiddenOnTrip(s.ActivityName)).Select(s => $"step '{s.Id}': a trip clearance may not take payment, issue a card or start an identity session")];
    }

    public static WorkflowDefinition Of(string code, int version, string name, IReadOnlyList<WorkflowStep> steps)
    {
        var place = new WorkflowStep(StepPrefix, StepTypes.Block, Next: EndStep) { Block = code, BlockVersion = version, Name = name };
        var (workflow, problems) = WorkflowBlocks.Expand(new WorkflowDefinition([place, new WorkflowStep(EndStep, StepTypes.End)]), (_, _) => steps);
        return problems.Count == 0 ? workflow : throw new InvalidOperationException(string.Join("; ", problems));
    }
}
