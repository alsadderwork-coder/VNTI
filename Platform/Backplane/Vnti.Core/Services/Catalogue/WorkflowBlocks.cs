namespace Vnti.Core.Services.Catalogue;

/// <summary>
/// Reusable workflow blocks (ADR-038 C7, decision D2). A block is a chain of steps a country publishes once and
/// places in many product workflows. When a product version is submitted every block step is replaced by a copy of
/// the block's steps, so the approved version and its running cases never change when the block changes later.
/// Inside a block an <c>end</c> step means "leave the block": it continues at the block step's <c>next</c>.
/// </summary>
public static class WorkflowBlocks
{
    /// <summary>Step types a block may hold. No officer task or grant: those decisions stay visible in the product workflow.</summary>
    public static readonly IReadOnlySet<string> Allowed = new HashSet<string>(StringComparer.Ordinal)
    {
        StepTypes.Activity, StepTypes.ExternalCheck, StepTypes.Policy, StepTypes.Branch, StepTypes.Timer, StepTypes.WaitForEvent,
        StepTypes.Parallel, StepTypes.Http, StepTypes.Notification, StepTypes.End,
    };

    public const int MaxSteps = 40;

    /// <summary>Problems with a block's own steps; empty when it may be published.</summary>
    public static IReadOnlyList<string> Validate(IReadOnlyList<WorkflowStep> steps)
    {
        var problems = new List<string>();
        if (steps.Count is 0 or > MaxSteps)
        {
            problems.Add($"a block has between 1 and {MaxSteps} steps");
            return problems;
        }

        foreach (var step in steps.Where(s => !Allowed.Contains(s.Type)))
        {
            problems.Add($"step '{step.Id}': a block may not hold {step.Type} steps");
        }

        if (!steps.Any(s => s.Type == StepTypes.End))
        {
            problems.Add("a block needs an end step, where it hands back to the workflow");
        }

        // Validate as a workflow of its own, except for the rule that a workflow needs an officer task.
        problems.AddRange(new WorkflowDefinition(steps).Issues().Where(i => i.Code != WorkflowIssueCodes.NoHumanTask).Select(i => i.Message));
        return problems;
    }

    /// <summary>
    /// Replaces every block step with the block's steps. <paramref name="resolve"/> returns the published steps of a
    /// block code and version of this country, or null when there is none. Problems are returned instead of thrown.
    /// </summary>
    public static (WorkflowDefinition Workflow, IReadOnlyList<string> Problems) Expand(WorkflowDefinition workflow, Func<string, int, IReadOnlyList<WorkflowStep>?> resolve)
    {
        var problems = new List<string>();
        var blockSteps = workflow.Steps.Where(s => s.Type == StepTypes.Block).ToList();
        if (blockSteps.Count == 0)
        {
            return (workflow, problems);
        }

        // Where a link to a block step must now go: the copy of the block's first step.
        var entry = new Dictionary<string, string?>(StringComparer.Ordinal);
        var copies = new Dictionary<string, List<WorkflowStep>>(StringComparer.Ordinal);
        foreach (var block in blockSteps)
        {
            var inner = block.Inline is { Count: > 0 } inline ? inline
                : block.Block is null || block.BlockVersion is null ? null : resolve(block.Block, block.BlockVersion.Value);
            if (inner is null || inner.Count == 0)
            {
                problems.Add(block.Inline is not null ? $"step '{block.Id}': a one-off block has no steps" : $"step '{block.Id}': block '{block.Block}' version {block.BlockVersion} is not published");
                continue;
            }

            var ends = inner.Where(s => s.Type == StepTypes.End).Select(s => s.Id).ToHashSet(StringComparer.Ordinal);
            var innerIds = inner.Select(s => s.Id).ToHashSet(StringComparer.Ordinal);
            string? Map(string? target) => target is null ? null : ends.Contains(target) ? block.Next : innerIds.Contains(target) ? $"{block.Id}:{target}" : target;
            string MapFact(string field)
            {
                foreach (var prefix in (string[])[WorkflowFacts.HttpPrefix, WorkflowFacts.InformationPrefix])
                {
                    if (field.StartsWith(prefix, StringComparison.Ordinal) && field.LastIndexOf('.') is var dot && dot > prefix.Length && innerIds.Contains(field[prefix.Length..dot]))
                    {
                        return $"{prefix}{block.Id}:{field[prefix.Length..]}";
                    }
                }

                return field;
            }

            entry[block.Id] = Map(inner[0].Id);
            copies[block.Id] = inner.Where(s => s.Type != StepTypes.End).Select(s => Retarget(s, Map, MapFact) with { Id = $"{block.Id}:{s.Id}", Name = s.Name ?? s.Id }).ToList();
        }

        if (problems.Count > 0)
        {
            return (workflow, problems);
        }

        string? Outer(string? target) => target is not null && entry.TryGetValue(target, out var to) ? to : target;
        var steps = new List<WorkflowStep>();
        foreach (var step in workflow.Steps)
        {
            if (copies.TryGetValue(step.Id, out var copy))
            {
                steps.AddRange(copy.Select(s => Retarget(s, Outer, f => f)));
            }
            else
            {
                steps.Add(Retarget(step, Outer, f => f));
            }
        }

        // The first step of the workflow may itself have been a block.
        if (workflow.Steps[0].Type == StepTypes.Block && entry[workflow.Steps[0].Id] is { } first)
        {
            var head = steps.FindIndex(s => s.Id == first);
            if (head > 0)
            {
                var moved = steps[head];
                steps.RemoveAt(head);
                steps.Insert(0, moved);
            }
        }

        return (new WorkflowDefinition(steps, Outer(workflow.TripEntry), workflow.TripAutoClear), problems);
    }

    private static WorkflowStep Retarget(WorkflowStep step, Func<string?, string?> map, Func<string, string> fact) => step with
    {
        Next = map(step.Next),
        Then = map(step.Then),
        Else = map(step.Else),
        OnTimeout = map(step.OnTimeout),
        Join = map(step.Join),
        Branches = step.Branches?.Select(b => map(b)!).ToList(),
        Cases = step.Cases?.Select(c => c with { Next = map(c.Next)!, Condition = MapCondition(c.Condition, fact) }).ToList(),
        Outcomes = step.Outcomes?.Select(o => o with { When = o.When is null ? null : MapCondition(o.When, fact) }).ToList(),
        Http = step.Http is null ? null : step.Http with { Body = step.Http.Body?.Select(b => b with { Fact = fact(b.Fact) }).ToList() },
    };

    private static ConditionGroup MapCondition(ConditionGroup group, Func<string, string> fact) => group with
    {
        Rules = group.Rules?.Select(r => r with { Field = fact(r.Field) }).ToList(),
        Groups = group.Groups?.Select(g => MapCondition(g, fact)).ToList(),
    };
}
