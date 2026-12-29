using NHibernate;
using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Core.Services.Applications;
using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Security;
using Vnti.Infra.Services.Applications;

namespace Vnti.Infra.Services.Workflow;

/// <summary>A step the run may be sent back to.</summary>
public sealed record ReturnTarget(string StepId, string Type, string? Name);

/// <summary>
/// What a person may do with a case's run now (ADR-045, as AMAN's EvaluateActions): the decisions of the human task
/// it waits at (null = every decision), the earlier steps it may return to, and whether it may be terminated.
/// </summary>
public sealed record WorkflowActionsView(string? CurrentStepId, WorkflowStatus? Status, IReadOnlyList<string>? Outcomes, IReadOnlyList<ReturnTarget> ReturnTargets, bool CanTerminate);

public sealed record ReturnToStepInput(string StepId, string Reason);

public sealed partial class SvcWorkflowRuntime
{
    public async Task<WorkflowActionsView> ActionsAsync(Guid applicationId, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var application = await session.GetAsync<DestinationApplication>(applicationId, cancellationToken) ?? throw ServiceProblemException.NotFound("application");
        var instance = await session.Query<WorkflowInstance>().SingleOrDefaultAsync(i => i.ApplicationId == applicationId, cancellationToken);
        if (instance is null || ApplicationLifecycle.IsFinal(application.Status))
        {
            return new WorkflowActionsView(instance?.CurrentStepId, instance?.Status, null, [], false);
        }

        var outcomes = await AllowedOutcomesAsync(application, cancellationToken);
        var targets = instance.Status == WorkflowStatus.WaitingHuman ? await ReturnTargetsAsync(instance, cancellationToken) : [];
        var canTerminate = instance.Status is WorkflowStatus.Running or WorkflowStatus.WaitingExternal or WorkflowStatus.WaitingHuman or WorkflowStatus.Failed;
        return new WorkflowActionsView(instance.CurrentStepId, instance.Status, outcomes, targets, canTerminate);
    }

    /// <summary>
    /// Sends a run that waits at a human task back to a step it already passed (AMAN ReturnToStep). The open task is
    /// cancelled, the case is assessed again from that step and the officer sees the new result.
    /// </summary>
    public async Task ReturnToStepAsync(Guid applicationId, ReturnToStepInput input, string actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        RequireReason(input.Reason);
        var session = unitOfWork.Session;
        var instance = await LockedInstanceAsync(applicationId, cancellationToken);
        if (instance.Status != WorkflowStatus.WaitingHuman)
        {
            throw ServiceProblemException.Conflict("not-at-human-task", "a run returns to an earlier step only while it waits for a decision");
        }

        if (!(await ReturnTargetsAsync(instance, cancellationToken)).Any(t => t.StepId == input.StepId))
        {
            throw ServiceProblemException.Invalid("bad-target", $"step '{input.StepId}' is not an earlier step of this run on its main path");
        }

        await CaseClaims.RequireAsync(session, applicationId, actor, timeProvider.GetUtcNow(), cancellationToken);
        var application = await session.GetAsync<DestinationApplication>(applicationId, LockMode.Upgrade, cancellationToken);
        var product = await session.GetAsync<ProductVersion>(instance.ProductVersionId, cancellationToken);
        var from = ProductDefinition.Parse(product.DefinitionJson).WorkflowFor(instance.Variant, instance.WorkflowJson).Get(instance.CurrentStepId);
        await CancelOpenTasksAsync(applicationId, cancellationToken);
        await CancelWaitsAsync(applicationId, cancellationToken);
        await LogAsync(instance, from, "returned", $"to {input.StepId} by {actor}: {input.Reason.Trim()}", cancellationToken);
        instance.CurrentStepId = input.StepId;
        instance.Status = WorkflowStatus.Running;
        instance.UpdatedAt = timeProvider.GetUtcNow();
        if (application.Status == ApplicationStatus.UnderReview)
        {
            await caseStatus.MoveAsync(application, ApplicationStatus.InAssessment, actor, $"returned to step {input.StepId}", cancellationToken);
        }

        await audit.AppendAsync(session, new AuditEntry(actor, "workflow.returned-to-step", AuditOutcomes.Succeeded, node.CountryValue, TargetType: nameof(DestinationApplication), TargetId: applicationId.ToString(), Reason: $"{from.Id} -> {input.StepId}: {input.Reason.Trim()}"), cancellationToken);
        await EnqueueAdvanceAsync(application, cancellationToken);
    }

    /// <summary>
    /// Stops the run (AMAN terminate). The case is never refused by this: it goes to a supervisor's manual review,
    /// where every decision stays open and must be recorded with its reasons as any other decision.
    /// </summary>
    public async Task TerminateAsync(Guid applicationId, string reason, string actor, CancellationToken cancellationToken)
    {
        RequireReason(reason);
        var session = unitOfWork.Session;
        var instance = await LockedInstanceAsync(applicationId, cancellationToken);
        var application = await session.GetAsync<DestinationApplication>(applicationId, LockMode.Upgrade, cancellationToken);
        if (instance.Status is WorkflowStatus.Completed or WorkflowStatus.Terminated || ApplicationLifecycle.IsFinal(application.Status))
        {
            throw ServiceProblemException.Conflict("run-ended", "the run has already ended");
        }

        await CaseClaims.RequireAsync(session, applicationId, actor, timeProvider.GetUtcNow(), cancellationToken);

        var product = await session.GetAsync<ProductVersion>(instance.ProductVersionId, cancellationToken);
        var step = ProductDefinition.Parse(product.DefinitionJson).WorkflowFor(instance.Variant, instance.WorkflowJson).Get(instance.CurrentStepId);
        await CancelOpenTasksAsync(applicationId, cancellationToken);
        await CancelWaitsAsync(applicationId, cancellationToken);
        await LogAsync(instance, step, "terminated", $"by {actor}: {reason.Trim()}", cancellationToken);
        instance.Status = WorkflowStatus.Terminated;
        instance.UpdatedAt = timeProvider.GetUtcNow();
        await session.SaveAsync(ReviewTask.Create(Guid.CreateVersion7(), applicationId, instance.Id, step.Id, Roles.Supervisor, timeProvider.GetUtcNow()), cancellationToken);
        if (application.Status is ApplicationStatus.InAssessment or ApplicationStatus.InformationRequested)
        {
            await caseStatus.MoveAsync(application, ApplicationStatus.UnderReview, actor, "workflow terminated: manual review", cancellationToken);
        }

        await audit.AppendAsync(session, new AuditEntry(actor, "workflow.terminated", AuditOutcomes.Succeeded, node.CountryValue, TargetType: nameof(DestinationApplication), TargetId: applicationId.ToString(), Reason: reason.Trim()), cancellationToken);
    }

    private async Task<IReadOnlyList<ReturnTarget>> ReturnTargetsAsync(WorkflowInstance instance, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var product = await session.GetAsync<ProductVersion>(instance.ProductVersionId, cancellationToken);
        var workflow = ProductDefinition.Parse(product.DefinitionJson).Workflow;
        var inBranches = StepsInsideParallels(workflow);
        var passed = await session.Query<WorkflowStepLog>().Where(l => l.InstanceId == instance.Id).OrderBy(l => l.OccurredAt).Select(l => l.StepId).ToListAsync(cancellationToken);
        return [.. passed.Distinct(StringComparer.Ordinal)
            .Where(id => id != instance.CurrentStepId && !inBranches.Contains(id))
            .Select(id => workflow.Steps.FirstOrDefault(s => s.Id == id))
            .Where(s => s is not null && s.Type is not (StepTypes.End or StepTypes.Parallel or StepTypes.AutoGrant))
            .Select(s => new ReturnTarget(s!.Id, s.Type, s.Name))];
    }

    /// <summary>Steps reachable from a parallel step's branches before its join: a return there would leave the join behind.</summary>
    private static HashSet<string> StepsInsideParallels(WorkflowDefinition workflow)
    {
        var inside = new HashSet<string>(StringComparer.Ordinal);
        foreach (var parallel in workflow.Steps.Where(s => s.Type == StepTypes.Parallel))
        {
            var pending = new Stack<string>(parallel.Branches ?? []);
            while (pending.TryPop(out var id))
            {
                if (id == parallel.Join || !inside.Add(id) || workflow.Steps.FirstOrDefault(s => s.Id == id) is not { } step)
                {
                    continue;
                }

                foreach (var next in step.Targets().OfType<string>())
                {
                    pending.Push(next);
                }
            }
        }

        return inside;
    }

    private async Task CancelOpenTasksAsync(Guid applicationId, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        foreach (var task in await unitOfWork.Session.Query<ReviewTask>().Where(t => t.ApplicationId == applicationId && (t.Status == ReviewTaskStatus.Open || t.Status == ReviewTaskStatus.Claimed)).ToListAsync(cancellationToken))
        {
            task.Status = ReviewTaskStatus.Cancelled;
            task.CompletedAt = now;
        }
    }

    private async Task<WorkflowInstance> LockedInstanceAsync(Guid applicationId, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var instance = await session.Query<WorkflowInstance>().SingleOrDefaultAsync(i => i.ApplicationId == applicationId, cancellationToken)
            ?? throw ServiceProblemException.NotFound("workflow run");
        await session.LockAsync(instance, LockMode.Upgrade, cancellationToken);
        return instance;
    }

    private static void RequireReason(string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length is < 3 or > 1000)
        {
            throw ServiceProblemException.Invalid("reason-required", "give a reason of 3 to 1000 characters");
        }
    }
}
