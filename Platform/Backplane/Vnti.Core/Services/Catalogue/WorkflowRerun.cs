using Vnti.Core.Domain.Enums;

namespace Vnti.Core.Services.Catalogue;

/// <summary>
/// ADR-092: "Run the checks again". Where such a run starts, and which activities it leaves out because the traveller would
/// be asked or charged again.
/// </summary>
public static class WorkflowRerun
{
    /// <summary>Activities that ask, charge or give the traveller something; their earlier result stands.</summary>
    public static bool Skips(string? activity) => activity is WorkflowActivities.Payment or WorkflowActivities.RequestInformation or WorkflowActivities.DestinationIdentity or WorkflowActivities.CardIssuance;

    /// <summary>
    /// The first check of a run: the country's own screening when it was put in front, else the step the designer marked, else
    /// the first check the run already passed, else the first check of the workflow.
    /// </summary>
    /// <param name="passed">The ids of the steps the run went through, in order.</param>
    public static string StartStep(WorkflowDefinition workflow, IEnumerable<string> passed)
    {
        ArgumentNullException.ThrowIfNull(workflow);
        var starts = Starts(workflow);
        if (workflow.First.Id.StartsWith(CountryScreeningPrefix, StringComparison.Ordinal))
        {
            return workflow.First.Id;
        }

        return workflow.Steps.FirstOrDefault(s => s.FirstCheck && starts.Contains(s.Id))?.Id
            ?? passed.FirstOrDefault(starts.Contains)
            ?? starts.FirstOrDefault()
            ?? workflow.First.Id;
    }

    public static bool CanStartAt(WorkflowDefinition workflow, string stepId) => Starts(workflow).Contains(stepId);

    /// <summary>The step an officer decides at: where a run that may not decide by itself, or cannot go on, ends.</summary>
    public static WorkflowStep OfficerStep(WorkflowDefinition workflow)
    {
        ArgumentNullException.ThrowIfNull(workflow);
        return workflow.Steps.First(s => s.Type == StepTypes.HumanTask);
    }

    /// <summary>Id prefix of the steps of the country's screening workflow in a run (OP item 11).</summary>
    public const string CountryScreeningPrefix = "country-screening:";

    /// <summary>The checks on the application's own path, nearest to the start first; a check inside a parallel step starts with that step.</summary>
    private static List<string> Starts(WorkflowDefinition workflow)
    {
        var found = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var pending = new Queue<string>([workflow.First.Id]);
        while (pending.TryDequeue(out var id))
        {
            if (!seen.Add(id) || workflow.Steps.FirstOrDefault(s => s.Id == id) is not { } step)
            {
                continue;
            }

            if (step.Type is StepTypes.Policy or StepTypes.Http or StepTypes.Parallel || (step.Type is StepTypes.ExternalCheck or StepTypes.Activity && !Skips(step.ActivityName)))
            {
                found.Add(id);
            }

            // A parallel step's branches start with it, never by themselves: only its join is on the path.
            foreach (var next in step.Type == StepTypes.Parallel ? [step.Join] : step.Targets())
            {
                if (next is not null)
                {
                    pending.Enqueue(next);
                }
            }
        }

        return found;
    }
}
