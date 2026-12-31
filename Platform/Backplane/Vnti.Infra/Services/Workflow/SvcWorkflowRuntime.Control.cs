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

/// <summary>
/// What a person may do with a case's run now (ADR-045, ADR-092): the decisions of the human task it waits at (null = every
/// decision), and whether the checks can run again, with the reason when they cannot.
/// </summary>
/// <param name="CheckingAgain">The checks an officer asked for are running now.</param>
public sealed record WorkflowActionsView(string? CurrentStepId, WorkflowStatus? Status, IReadOnlyList<string>? Outcomes, bool CanRunAgain, string? RunAgainProblem = null, bool CheckingAgain = false);

public sealed partial class SvcWorkflowRuntime
{
    /// <summary>A run that did nothing for this long is taken as stuck, so its checks can be asked for again.</summary>
    public static readonly TimeSpan StuckAfter = TimeSpan.FromMinutes(10);

    public async Task<WorkflowActionsView> ActionsAsync(Guid applicationId, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var application = await session.GetAsync<DestinationApplication>(applicationId, cancellationToken) ?? throw ServiceProblemException.NotFound("application");
        var instance = await session.Query<WorkflowInstance>().SingleOrDefaultAsync(i => i.ApplicationId == applicationId, cancellationToken);
        var problem = RunAgainProblem(application, instance);
        return new WorkflowActionsView(instance?.CurrentStepId, instance?.Status,
            instance is null || ApplicationLifecycle.IsFinal(application.Status) ? null : await AllowedOutcomesAsync(application, cancellationToken),
            problem is null, problem, instance is { ChecksAgain: true, Status: WorkflowStatus.Running or WorkflowStatus.WaitingExternal });
    }

    /// <summary>
    /// ADR-092: runs every check of the case again from the first one, at an officer's word. The traveller is asked nothing and
    /// pays nothing, and the case comes back to the officer whatever the checks say: this run never decides. It works on a
    /// run that waits, failed or hangs too. The officer keeps the claim.
    /// </summary>
    public async Task RunAgainAsync(Guid applicationId, string reason, string actor, CancellationToken cancellationToken)
    {
        RequireReason(reason);
        var session = unitOfWork.Session;
        var instance = await LockedInstanceAsync(applicationId, cancellationToken);
        var application = await session.GetAsync<DestinationApplication>(applicationId, LockMode.Upgrade, cancellationToken);
        if (RunAgainProblem(application, instance) is { } problem)
        {
            throw ServiceProblemException.Conflict(problem, problem switch
            {
                "decided" => "the application is decided",
                "waits-for-traveller" => "the traveller has to answer or pay first",
                _ => "the checks are running now",
            });
        }

        var now = timeProvider.GetUtcNow();
        var held = await CaseClaims.RequireAsync(session, applicationId, actor, now, cancellationToken);
        var product = await session.GetAsync<ProductVersion>(instance.ProductVersionId, cancellationToken);
        var workflow = ProductDefinition.Parse(product.DefinitionJson).WorkflowFor(instance);
        var from = workflow.Get(instance.CurrentStepId);
        var passed = await session.Query<WorkflowStepLog>().Where(l => l.InstanceId == instance.Id).OrderBy(l => l.OccurredAt).Select(l => l.StepId).ToListAsync(cancellationToken);
        var start = WorkflowRerun.StartStep(workflow, passed);
        await CancelRunTasksAsync(applicationId, cancellationToken);
        await CancelWaitsAsync(applicationId, cancellationToken);
        // Checks that ran side by side start again too; without this the join would find them all finished.
        foreach (var branch in await session.Query<WorkflowBranch>().Where(b => b.InstanceId == instance.Id).ToListAsync(cancellationToken))
        {
            branch.CurrentStepId = branch.StartStepId;
            branch.Status = WorkflowBranchStatus.Running;
            branch.UpdatedAt = now;
        }

        // The claim stays with the officer while no task of the run is open.
        var control = ReviewTask.Create(Guid.CreateVersion7(), applicationId, instance.Id, CaseClaims.ControlStep, held.RequiredRole, now);
        CaseClaims.Claim(control, actor, now);
        await session.SaveAsync(control, cancellationToken);
        await LogAsync(instance, from, "checks run again", $"from {start} by {actor}: {reason.Trim()}", cancellationToken);
        instance.ChecksAgain = true;
        instance.CurrentStepId = start;
        instance.Status = WorkflowStatus.Running;
        instance.UpdatedAt = now;
        if (application.Status == ApplicationStatus.UnderReview)
        {
            await caseStatus.MoveAsync(application, ApplicationStatus.InAssessment, actor, "the checks run again", cancellationToken);
        }

        await audit.AppendAsync(session, new AuditEntry(actor, "workflow.checks-run-again", AuditOutcomes.Succeeded, node.CountryValue, TargetType: nameof(DestinationApplication), TargetId: applicationId.ToString(), Reason: $"{from.Id} -> {start}: {reason.Trim()}"), cancellationToken);
        await EnqueueAdvanceAsync(application, cancellationToken);
    }

    /// <summary>Why the checks cannot run again now, or null.</summary>
    private string? RunAgainProblem(DestinationApplication application, WorkflowInstance? instance) =>
        instance is null || instance.TripCheckId is not null || instance.Status == WorkflowStatus.Completed || ApplicationLifecycle.IsFinal(application.Status) ? "decided"
        : application.Status is ApplicationStatus.InformationRequested or ApplicationStatus.AwaitingPayment ? "waits-for-traveller"
        : instance.Status == WorkflowStatus.Running && timeProvider.GetUtcNow() - instance.UpdatedAt < StuckAfter ? "running"
        : null;

    /// <summary>Ends the run's own tasks and the one that only carried a claim; a re-screening or trip task beside the run stays.</summary>
    private async Task CancelRunTasksAsync(Guid applicationId, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        foreach (var task in (await CaseClaims.OpenTasksAsync(unitOfWork.Session, applicationId, cancellationToken)).Where(CaseClaims.OfTheRun))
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
