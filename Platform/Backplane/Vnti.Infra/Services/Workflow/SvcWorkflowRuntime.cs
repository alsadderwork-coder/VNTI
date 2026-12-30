using System.Text.Json;
using NHibernate;
using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Core.Services.Applications;
using Vnti.Core.Services.Assessments;
using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Messaging;
using Vnti.Core.Services.Providers;
using Vnti.Infra.Messaging;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Security.Chip;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Assessments;
using Vnti.Infra.Services.Audit;
using Vnti.Infra.Services.Authorisations;
using Vnti.Infra.Services.Exchange;
using Vnti.Infra.Services.Integrations;
using Vnti.Infra.Services.Movement;
using Vnti.Infra.Services.Notifications;
using Vnti.Infra.Services.Payments;
using Vnti.Infra.Services.Scheduling;
using Vnti.Infra.Services.Trips;
using Vnti.Infra.Settings;

namespace Vnti.Infra.Services.Workflow;

/// <summary>
/// VNTI-owned workflow runtime (ADR-007). Instances are persisted and pinned to the product version
/// they started on. A run advances step by step until it waits for a human or ends; each step is
/// logged. External calls that fail produce Unavailable results, which the policy reads as Unknown.
/// Automation may grant but never refuse: refusal is only possible through a human task.
/// </summary>
public sealed partial class SvcWorkflowRuntime(
    UnitOfWork unitOfWork,
    SvcAudit audit,
    SvcCaseStatus caseStatus,
    SvcAuthorisations authorisations,
    SvcScreening screening,
    SvcFeeCheckout fees,
    ISltdProvider sltd,
    SvcDestinationIdentity destinationIdentity,
    SvcWorkflowFacts facts,
    SvcWorkflowHttp http,
    SvcTripChecks trips,
    SvcRiskAssessment risk,
    SvcRiskMatrices riskMatrices,
    Settings.SvcCountrySettings settings,
    SvcCountryForms forms,
    Notifications.SvcStaffNotifications staffNotifications,
    NodeSettings node,
    TimeProvider timeProvider)
{
    public const string Actor = "workflow";
    private const int MaxStepsPerRun = 100;
    private const int Batch = 50;

    /// <summary>Everything one run needs, read once per run.</summary>
    private sealed record Run(DestinationApplication Application, ProductVersion Product, ProductDefinition Definition, SubmissionPackageV1 Package, WorkflowInstance Instance)
    {
        /// <summary>ADR-049 decision 6: the workflow this case runs (the nationality workflow it started with, or the product's own).</summary>
        public WorkflowDefinition Workflow { get; } = Definition.WorkflowFor(Instance);
    }

    public async Task StartAsync(DestinationApplication application, ProductVersion product, CancellationToken cancellationToken)
    {
        var definition = ProductDefinition.Parse(product.DefinitionJson);
        var now = timeProvider.GetUtcNow();
        // ADR-049 decision 6: the workflow this country set for the applicant's nationality, else the product's own.
        var variant = definition.VariantFor(application.Nationality);
        var workflow = definition.WorkflowFor(variant);
        // OP item 11: the country's own screening workflow (a published block chosen in Country settings) runs first on
        // every application received, whatever the service's workflow is; then the service's workflow starts.
        var combined = await WithCountryScreeningAsync(workflow, cancellationToken);
        var instance = WorkflowInstance.Create(Guid.CreateVersion7(), application.Id, product.Id, (combined ?? workflow).First.Id, now);
        instance.Variant = variant;
        if (combined is not null)
        {
            instance.WorkflowJson = System.Text.Json.JsonSerializer.Serialize(combined, ProductDefinition.JsonOptions);
        }
        await unitOfWork.Session.SaveAsync(instance, cancellationToken);
        await EnqueueAdvanceAsync(application, cancellationToken);
    }

    /// <summary>
    /// OP item 11: the service's workflow with the country's screening workflow in front of it, from the latest published
    /// version of the block named in Country settings; null when none is set or it is not published (the service's workflow alone runs).
    /// </summary>
    private async Task<WorkflowDefinition?> WithCountryScreeningAsync(WorkflowDefinition workflow, CancellationToken cancellationToken)
    {
        var code = (await settings.ActiveAsync(cancellationToken)).Body.CaseHandling?.ScreeningWorkflow;
        if (string.IsNullOrWhiteSpace(code))
        {
            return null;
        }

        var block = await unitOfWork.Session.Query<WorkflowBlock>().Where(b => b.Code == code && b.Status == WorkflowBlockStatus.Published)
            .OrderByDescending(b => b.VersionNumber).FirstOrDefaultAsync(cancellationToken);
        if (block is null)
        {
            await audit.AppendAsync(unitOfWork.Session, new AuditEntry(Actor, "workflow.screening-missing", AuditOutcomes.Failed, Reason: $"screening workflow '{code}' has no published version; the service's workflow runs alone"), cancellationToken);
            return null;
        }

        var head = new WorkflowStep(CountryScreeningStep, StepTypes.Block, Next: workflow.First.Id) { Block = code, BlockVersion = block.VersionNumber, Name = block.Name };
        var (expanded, problems) = WorkflowBlocks.Expand(workflow with { Steps = [head, .. workflow.Steps] },
            (c, v) => c == code && v == block.VersionNumber ? SvcWorkflowBlocks.Steps(block) : null);
        return problems.Count == 0 ? expanded : null;
    }

    /// <summary>OP item 11: id of the screening workflow's place in a case's run; its steps are named country-screening:&lt;step&gt;.</summary>
    public const string CountryScreeningStep = "country-screening";

    public async Task AdvanceAsync(Guid applicationId, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var instance = await session.Query<WorkflowInstance>().SingleOrDefaultAsync(i => i.ApplicationId == applicationId, cancellationToken);
        if (instance is null)
        {
            return;
        }

        await session.LockAsync(instance, LockMode.Upgrade, cancellationToken);
        if (instance.Status != WorkflowStatus.Running)
        {
            return;
        }

        var application = await session.GetAsync<DestinationApplication>(applicationId, LockMode.Upgrade, cancellationToken);
        var product = await session.GetAsync<ProductVersion>(instance.ProductVersionId, cancellationToken);
        var definition = ProductDefinition.Parse(product.DefinitionJson);
        var run = new Run(application, product, definition, caseStatus.ReadPackage(application), instance);

        for (var i = 0; i < MaxStepsPerRun; i++)
        {
            var step = run.Workflow.Get(instance.CurrentStepId);
            switch (step.Type)
            {
                case StepTypes.ExternalCheck or StepTypes.Activity:
                    if (await RunActivityAsync(run, step, branch: null, cancellationToken))
                    {
                        Wait(instance);
                        return;
                    }

                    instance.CurrentStepId = step.Next!;
                    break;

                case StepTypes.Timer or StepTypes.WaitForEvent when run.Instance.ChecksAgain:
                    instance.CurrentStepId = await PassWaitAsync(run, step, cancellationToken);
                    break;

                case StepTypes.Timer or StepTypes.WaitForEvent:
                    await OpenWaitAsync(run, step, branch: null, cancellationToken);
                    Wait(instance);
                    return;

                case StepTypes.Parallel:
                    if (!await RunBranchesAsync(run, step, cancellationToken))
                    {
                        Wait(instance);
                        return;
                    }

                    await LogAsync(instance, step, "joined", $"every branch reached {step.Join}", cancellationToken);
                    instance.CurrentStepId = step.Join!;
                    break;

                case StepTypes.Policy:
                    var round = await EvaluateAsync(application, product, definition, run.Package, cancellationToken);
                    await LogAsync(instance, step, $"round {round.Round}", string.Join(", ", round.Findings.GroupBy(f => f.Outcome).Select(g => $"{g.Key}: {g.Count()}")), cancellationToken);
                    instance.CurrentStepId = step.Next!;
                    break;

                case StepTypes.Branch:
                    // ADR-038 C5: cases with typed conditions, or the legacy when; the same rules as the dry run.
                    var (target, why) = WorkflowBranching.Choose(step, await facts.ForAsync(application, run.Package, instance, cancellationToken));
                    await LogAsync(instance, step, step.Cases is { Count: > 0 } ? (target == step.Else ? "else" : "case") : (target == step.Then ? "then" : "else"), why, cancellationToken);
                    instance.CurrentStepId = target!;
                    break;

                case StepTypes.Http or StepTypes.Notification:
                    await RunIntegrationStepAsync(run, step, cancellationToken);
                    instance.CurrentStepId = step.Next!;
                    break;

                case StepTypes.Block:
                    // Blocks are copied in when a version is submitted; a pinned version never holds one.
                    await FailAsync(run, step, "block steps must be expanded before publication", cancellationToken);
                    return;

                case StepTypes.HumanTask:
                    await OpenReviewTaskAsync(application, instance, step, cancellationToken);
                    return;

                case StepTypes.AutoGrant when instance.ChecksAgain:
                    // ADR-092: an officer asked for this run, so an officer decides, whatever it found.
                    instance.CurrentStepId = step.Else ?? WorkflowRerun.OfficerStep(run.Workflow).Id;
                    await LogAsync(instance, step, "blocked", $"the checks were run again by an officer; routed to {instance.CurrentStepId}", cancellationToken);
                    break;

                case StepTypes.End when instance.ChecksAgain && !ApplicationLifecycle.IsFinal(application.Status):
                    await LogAsync(instance, step, "blocked", "the checks were run again by an officer, who decides", cancellationToken);
                    await OpenReviewTaskAsync(application, instance, WorkflowRerun.OfficerStep(run.Workflow), cancellationToken);
                    return;

                case StepTypes.AutoGrant:
                    if (!PolicyEvaluator.AllSatisfied(await LatestOutcomesAsync(application.Id, cancellationToken)))
                    {
                        // Anything short of all Satisfied is never granted here. OP item 32: it goes to the step the workflow
                        // named; a definition from before that goes to its first officer task.
                        instance.CurrentStepId = step.Else ?? WorkflowRerun.OfficerStep(run.Workflow).Id;
                        await LogAsync(instance, step, "blocked", $"not every finding is Satisfied; routed to {instance.CurrentStepId}", cancellationToken);
                        break;
                    }

                    await LogAsync(instance, step, "granted", null, cancellationToken);
                    await session.SaveAsync(Decision.Create(Guid.CreateVersion7(), application.Id, DecisionOutcome.Grant, automated: true, Actor, "all-findings-satisfied", "Every policy finding was Satisfied.", application.ProductVersionNumber, timeProvider.GetUtcNow()), cancellationToken);
                    await authorisations.GrantAsync(application, definition, run.Package, Actor, "automated grant: every finding Satisfied", cancellationToken);
                    instance.CurrentStepId = step.Next!;
                    break;

                case StepTypes.End:
                    instance.Status = WorkflowStatus.Completed;
                    instance.UpdatedAt = timeProvider.GetUtcNow();
                    await LogAsync(instance, step, "completed", instance.TripCheckId is null ? null : "trip check answered", cancellationToken);
                    if (instance.TripCheckId is null)
                    {
                        // ADR-041: a trip declared while the application's own run was still going starts now.
                        await trips.StartQueuedAsync(application, cancellationToken);
                    }
                    else
                    {
                        await trips.CompleteRunAsync(application, instance, failed: false, cancellationToken);
                    }

                    return;

                default:
                    await FailAsync(run, step, $"unknown step type {step.Type}", cancellationToken);
                    return;
            }

            instance.UpdatedAt = timeProvider.GetUtcNow();
        }

        if (instance is { ChecksAgain: true, TripCheckId: null })
        {
            await FailAsync(run, run.Workflow.Get(instance.CurrentStepId), "the workflow did not end", cancellationToken);
            return;
        }

        instance.Status = WorkflowStatus.Failed;
        await audit.AppendAsync(session, new AuditEntry(Actor, "workflow.step-limit", AuditOutcomes.Failed, TargetType: nameof(WorkflowInstance), TargetId: instance.Id.ToString()), cancellationToken);
        await trips.CompleteRunAsync(application, instance, failed: true, cancellationToken);
    }

    /// <summary>A run that cannot continue fails; a trip run answers "action needed" and closes again (ADR-041).</summary>
    private async Task FailAsync(Run run, WorkflowStep step, string detail, CancellationToken cancellationToken)
    {
        if (run.Instance is { ChecksAgain: true, TripCheckId: null })
        {
            // ADR-092: a check that fails again is shown as not completed, and the officer decides by hand.
            await RecordAsync(run.Application, step.ActivityName ?? step.Id, CheckStatus.Unavailable, "unavailable", detail, cancellationToken);
            await LogAsync(run.Instance, step, "failed", $"{detail}; an officer decides", cancellationToken);
            await OpenReviewTaskAsync(run.Application, run.Instance, WorkflowRerun.OfficerStep(run.Workflow), cancellationToken);
            return;
        }

        run.Instance.Status = WorkflowStatus.Failed;
        await LogAsync(run.Instance, step, "failed", detail, cancellationToken);
        await trips.CompleteRunAsync(run.Application, run.Instance, failed: true, cancellationToken);
    }

    /// <summary>
    /// Fires every open wait for <paramref name="eventName"/> on the application's run. Returns false
    /// when nothing was waiting for it. Countries signal their own events; system events (payment) are
    /// raised only by the platform.
    /// </summary>
    public async Task<bool> SignalAsync(Guid applicationId, string eventName, string actor, bool system, CancellationToken cancellationToken)
    {
        if (!WorkflowDefinition.IsEventName(eventName))
        {
            throw ServiceProblemException.Invalid("event", "an event name is letters and digits");
        }

        if (!system && SystemEvents.IsReserved(eventName))
        {
            throw ServiceProblemException.Forbidden("system-event", $"'{eventName}' is raised by the platform only");
        }

        var session = unitOfWork.Session;
        var waits = await session.Query<WorkflowWait>()
            .Where(w => w.ApplicationId == applicationId && w.Status == WorkflowWaitStatus.Open && w.Kind == WorkflowWaitKind.Event && w.EventName == eventName)
            .OrderBy(w => w.CreatedAt).ToListAsync(cancellationToken);
        if (!system && waits.Count > 0)
        {
            await CaseClaims.RequireAsync(session, applicationId, actor, timeProvider.GetUtcNow(), cancellationToken);
        }

        foreach (var wait in waits)
        {
            await ResumeAsync(wait, WorkflowWaitStatus.Fired, actor, cancellationToken);
        }

        if (waits.Count > 0)
        {
            await audit.AppendAsync(session, new AuditEntry(actor, "workflow.signal", AuditOutcomes.Succeeded, TargetType: nameof(WorkflowInstance), TargetId: waits[0].InstanceId.ToString(), Reason: eventName), cancellationToken);
        }

        return waits.Count > 0;
    }

    /// <summary>Open waits whose time has come: timers, and event waits that timed out.</summary>
    public async Task<IReadOnlyList<Guid>> DueWaitsAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        return await unitOfWork.Session.Query<WorkflowWait>()
            .Where(w => w.Status == WorkflowWaitStatus.Open && w.DueAt != null && w.DueAt <= now)
            .OrderBy(w => w.DueAt).Select(w => w.Id).Take(Batch).ToListAsync(cancellationToken);
    }

    public async Task FireDueWaitAsync(Guid waitId, CancellationToken cancellationToken)
    {
        var wait = await unitOfWork.Session.GetAsync<WorkflowWait>(waitId, LockMode.Upgrade, cancellationToken);
        if (wait is null || wait.Status != WorkflowWaitStatus.Open || wait.DueAt is null || wait.DueAt > timeProvider.GetUtcNow())
        {
            return;
        }

        await ResumeAsync(wait, wait.Kind == WorkflowWaitKind.Timer ? WorkflowWaitStatus.Fired : WorkflowWaitStatus.TimedOut, SvcScheduledJobs.Actor, cancellationToken);
    }

    /// <summary>A withdrawn or closed case leaves nothing waiting.</summary>
    public async Task CancelWaitsAsync(Guid applicationId, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        foreach (var wait in await unitOfWork.Session.Query<WorkflowWait>().Where(w => w.ApplicationId == applicationId && w.Status == WorkflowWaitStatus.Open).ToListAsync(cancellationToken))
        {
            wait.Status = WorkflowWaitStatus.Cancelled;
            wait.ResolvedAt = now;
        }
    }

    /// <summary>
    /// ADR-084: a run closed because the traveller discarded the unpaid application waits again where it stopped, so the
    /// payment resumes it. Nothing happens when the run had not started.
    /// </summary>
    public async Task ReopenWaitsAsync(Guid applicationId, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var cancelled = await session.Query<WorkflowWait>().Where(w => w.ApplicationId == applicationId && w.Status == WorkflowWaitStatus.Cancelled).ToListAsync(cancellationToken);
        if (cancelled.Count == 0)
        {
            return;
        }

        var closedAt = cancelled.Max(w => w.ResolvedAt);
        foreach (var wait in cancelled.Where(w => w.ResolvedAt == closedAt))
        {
            wait.Status = WorkflowWaitStatus.Open;
            wait.ResolvedAt = null;
        }

        var instance = await session.GetAsync<WorkflowInstance>(cancelled[0].InstanceId, LockMode.Upgrade, cancellationToken);
        Wait(instance);
    }

    /// <summary>OP item 28: whether the run waits for the traveller's answer to a request it made itself.</summary>
    public async Task<bool> WaitsForInformationAsync(Guid applicationId, CancellationToken cancellationToken) =>
        await unitOfWork.Session.Query<WorkflowWait>().AnyAsync(w => w.ApplicationId == applicationId && w.Status == WorkflowWaitStatus.Open && w.Kind == WorkflowWaitKind.Event && w.EventName == SystemEvents.InformationProvided, cancellationToken);

    /// <summary>Open waits of an application, for the officer's case view.</summary>
    public async Task<IReadOnlyList<WorkflowWait>> OpenWaitsAsync(Guid applicationId, CancellationToken cancellationToken) =>
        await unitOfWork.Session.Query<WorkflowWait>().Where(w => w.ApplicationId == applicationId && w.Status == WorkflowWaitStatus.Open).OrderBy(w => w.CreatedAt).ToListAsync(cancellationToken);

    private async Task ResumeAsync(WorkflowWait wait, WorkflowWaitStatus result, string actor, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var now = timeProvider.GetUtcNow();
        var instance = await session.GetAsync<WorkflowInstance>(wait.InstanceId, LockMode.Upgrade, cancellationToken);
        var application = await session.GetAsync<DestinationApplication>(wait.ApplicationId, cancellationToken);
        wait.ResolvedAt = now;
        wait.ResolvedBy = actor;
        // A granted case is final, but its run may be reopened for a trip (ADR-041).
        if (instance.Status is WorkflowStatus.Completed or WorkflowStatus.Failed || (ApplicationLifecycle.IsFinal(application.Status) && instance.TripCheckId is null))
        {
            wait.Status = WorkflowWaitStatus.Cancelled;
            return;
        }

        wait.Status = result;
        var product = await session.GetAsync<ProductVersion>(instance.ProductVersionId, cancellationToken);
        var step = ProductDefinition.Parse(product.DefinitionJson).WorkflowFor(instance).Get(wait.StepId);
        var next = result == WorkflowWaitStatus.TimedOut && step.Type == StepTypes.WaitForEvent ? step.OnTimeout! : step.Next!;
        if (step.ActivityName == WorkflowActivities.Payment)
        {
            await RecordAsync(application, WorkflowActivities.Payment, CheckStatus.Completed, ActivityResults.Passed, "payment confirmed by the provider", cancellationToken);
        }
        else if (step.ActivityName == WorkflowActivities.ConsultIssuer && result == WorkflowWaitStatus.TimedOut)
        {
            await trips.RecordIssuerTimeoutAsync(application, cancellationToken);
        }
        else if (step.ActivityName == WorkflowActivities.RequestInformation)
        {
            // OP item 28: no answer in time is a result for the workflow (and an officer) to weigh, never a refusal.
            var answered = result != WorkflowWaitStatus.TimedOut;
            await RecordAsync(application, WorkflowActivities.RequestInformation, CheckStatus.Completed, answered ? ActivityResults.Passed : ActivityResults.Failed,
                answered ? "the traveller answered" : "no answer within the reply period", cancellationToken);
            // ADR-071: each information step keeps its own result, so a later condition can tell two of them apart.
            SvcWorkflowFacts.Save(instance, new Dictionary<string, string>(StringComparer.Ordinal) { [$"{WorkflowFacts.InformationPrefix}{step.Id}.result"] = answered ? ActivityResults.Passed : ActivityResults.Failed });
            if (!answered)
            {
                foreach (var open in await session.Query<InformationRequest>().Where(r => r.ApplicationId == application.Id && r.Status == InformationRequestStatus.Open).ToListAsync(cancellationToken))
                {
                    open.Status = InformationRequestStatus.Expired;
                }
            }

            if (application.Status == ApplicationStatus.InformationRequested)
            {
                await caseStatus.MoveAsync(application, ApplicationStatus.InAssessment, actor, answered ? "information provided" : "no answer in time", cancellationToken);
            }
        }

        await LogAsync(instance, step, result == WorkflowWaitStatus.TimedOut ? "timed out" : step.Type == StepTypes.Timer ? "elapsed" : "received", wait.EventName, cancellationToken);
        if (wait.BranchId is { } branchId)
        {
            var branch = await session.GetAsync<WorkflowBranch>(branchId, LockMode.Upgrade, cancellationToken);
            branch.CurrentStepId = next;
            branch.Status = WorkflowBranchStatus.Running;
            branch.UpdatedAt = now;
        }
        else
        {
            instance.CurrentStepId = next;
        }

        if (instance.Status == WorkflowStatus.WaitingExternal)
        {
            instance.Status = WorkflowStatus.Running;
            instance.UpdatedAt = now;
            await EnqueueAdvanceAsync(application, cancellationToken);
        }
    }

    /// <summary>
    /// Runs every branch of a parallel step that is not waiting, as far as it can go. Returns true once
    /// every branch has reached the join.
    /// </summary>
    private async Task<bool> RunBranchesAsync(Run run, WorkflowStep parallel, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var branches = await session.Query<WorkflowBranch>().Where(b => b.InstanceId == run.Instance.Id && b.ParallelStepId == parallel.Id).ToListAsync(cancellationToken);
        if (branches.Count == 0)
        {
            foreach (var start in parallel.Branches!)
            {
                var created = WorkflowBranch.Create(Guid.CreateVersion7(), run.Instance.Id, parallel.Id, start, timeProvider.GetUtcNow());
                await session.SaveAsync(created, cancellationToken);
                branches.Add(created);
            }

            await LogAsync(run.Instance, parallel, "started", $"{branches.Count} branches: {string.Join(", ", parallel.Branches!)}", cancellationToken);
        }

        foreach (var branch in branches.Where(b => b.Status == WorkflowBranchStatus.Running))
        {
            for (var i = 0; i < MaxStepsPerRun && branch.Status == WorkflowBranchStatus.Running; i++)
            {
                if (branch.CurrentStepId == parallel.Join)
                {
                    branch.Status = WorkflowBranchStatus.Completed;
                    break;
                }

                var step = run.Workflow.Get(branch.CurrentStepId);
                if (step.Type is StepTypes.Timer or StepTypes.WaitForEvent && run.Instance.ChecksAgain)
                {
                    branch.CurrentStepId = await PassWaitAsync(run, step, cancellationToken);
                }
                else if (step.Type is StepTypes.Timer or StepTypes.WaitForEvent)
                {
                    await OpenWaitAsync(run, step, branch, cancellationToken);
                    branch.Status = WorkflowBranchStatus.Waiting;
                }
                else if (step.Type is StepTypes.Http or StepTypes.Notification)
                {
                    await RunIntegrationStepAsync(run, step, cancellationToken);
                    branch.CurrentStepId = step.Next!;
                }
                else
                {
                    // The validator allows only activities other than payment here, so nothing else waits.
                    await RunActivityAsync(run, step, branch, cancellationToken);
                    branch.CurrentStepId = step.Next!;
                }
            }

            branch.UpdatedAt = timeProvider.GetUtcNow();
        }

        return branches.All(b => b.Status == WorkflowBranchStatus.Completed);
    }

    private async Task OpenWaitAsync(Run run, WorkflowStep step, WorkflowBranch? branch, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var (kind, name, due, detail) = step.Type == StepTypes.Timer
            ? (WorkflowWaitKind.Timer, (string?)null, (DateTimeOffset?)now.AddMinutes(step.Minutes!.Value), $"until {now.AddMinutes(step.Minutes!.Value):O}")
            : (WorkflowWaitKind.Event, step.Event, step.TimeoutMinutes is { } timeout ? now.AddMinutes(timeout) : null, step.Event);
        await unitOfWork.Session.SaveAsync(WorkflowWait.Create(Guid.CreateVersion7(), run.Instance.Id, run.Application.Id, branch?.Id, step.Id, kind, name, due, now), cancellationToken);
        await LogAsync(run.Instance, step, "waiting", detail, cancellationToken);
    }

    /// <summary>
    /// ADR-092: a run repeated by an officer never waits for time or for an event of the first run. An event that came then
    /// counts; one that never came is recorded as not completed and the run goes the way of its timeout.
    /// </summary>
    private async Task<string> PassWaitAsync(Run run, WorkflowStep step, CancellationToken cancellationToken)
    {
        if (step.Type == StepTypes.Timer)
        {
            await LogAsync(run.Instance, step, "skipped", "the checks run again without waiting", cancellationToken);
            return step.Next!;
        }

        if (await unitOfWork.Session.Query<WorkflowWait>().AnyAsync(w => w.InstanceId == run.Instance.Id && w.StepId == step.Id && w.Status == WorkflowWaitStatus.Fired, cancellationToken))
        {
            await LogAsync(run.Instance, step, "received", $"{step.Event}, in the first run", cancellationToken);
            return step.Next!;
        }

        await RecordAsync(run.Application, step.Event!, CheckStatus.Unavailable, "unavailable", $"'{step.Event}' was never received", cancellationToken);
        await LogAsync(run.Instance, step, "timed out", $"{step.Event} was never received", cancellationToken);
        return step.OnTimeout ?? step.Next!;
    }

    private void Wait(WorkflowInstance instance)
    {
        instance.Status = WorkflowStatus.WaitingExternal;
        instance.UpdatedAt = timeProvider.GetUtcNow();
    }

    /// <summary>
    /// Runs one business activity and records its result as an external check, so policy rules and
    /// branch conditions can read it. Returns true when the run must wait (payment, destination identity).
    /// </summary>
    /// <summary>
    /// ADR-038: an HTTP call through a named connection, or a message to the traveller. Neither waits. An HTTP result is
    /// saved as facts of the run (status, result, outputs) that later conditions read.
    /// </summary>
    private async Task RunIntegrationStepAsync(Run run, WorkflowStep step, CancellationToken cancellationToken)
    {
        if (step.Type == StepTypes.Http)
        {
            var current = await facts.ForAsync(run.Application, run.Package, run.Instance, cancellationToken);
            var result = await http.CallAsync(step.Http!, WithPersonalData(current, run.Package, step.Http!), cancellationToken);
            var saved = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [$"{WorkflowFacts.HttpPrefix}{step.Id}.result"] = result.Result,
            };
            if (result.Status is { } status)
            {
                saved[$"{WorkflowFacts.HttpPrefix}{step.Id}.status"] = status.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }

            foreach (var (name, value) in result.Outputs)
            {
                saved[$"{WorkflowFacts.HttpPrefix}{step.Id}.{name}"] = value;
            }

            SvcWorkflowFacts.Save(run.Instance, saved);
            await LogAsync(run.Instance, step, result.Result, result.Detail, cancellationToken);
            return;
        }

        var notification = step.Notification!;
        var message = Core.Services.Notifications.NotificationTemplateRules.Render(notification.Message, new Dictionary<string, string?>
        {
            ["applicationNumber"] = run.Application.ApplicationNumber,
            ["destination"] = node.CountryValue,
            ["status"] = ApplicationLifecycle.ToTravellerStatus(run.Application.Status).ToString(),
            ["nextAction"] = null,
        });
        var told = new List<string>();
        if (notification.ToTraveller && !run.Instance.ChecksAgain)
        {
            await caseStatus.NotifyHomeAsync(run.Application, new StatusExtras(NextAction: message), cancellationToken);
            told.Add("traveller");
        }

        // ADR-071: officers are told in the government portal.
        if (notification.ToOfficers)
        {
            var officers = await staffNotifications.NotifyAsync(run.Application, notification.OfficerRole!, message, cancellationToken);
            told.Add($"{officers} officer(s)");
        }

        await LogAsync(run.Instance, step, "sent", string.Join(", ", told), cancellationToken);
    }

    /// <summary>Adds the personal fields the step sends; the facts conditions read never hold them.</summary>
    private static IReadOnlyDictionary<string, string?> WithPersonalData(IReadOnlyDictionary<string, string?> current, SubmissionPackageV1 package, HttpStepConfig step)
    {
        if (step.PersonalFields().Count == 0)
        {
            return current;
        }

        var all = new Dictionary<string, string?>(current, StringComparer.Ordinal)
        {
            [HttpFacts.GivenNames] = package.Applicant.GivenNames,
            [HttpFacts.Surname] = package.Applicant.Surname,
            [HttpFacts.DateOfBirth] = package.Applicant.DateOfBirth.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            [HttpFacts.DocumentNumber] = package.Document.Number,
            [HttpFacts.DocumentType] = package.Document.DocumentType,
            [HttpFacts.DocumentIssuingCountry] = package.Document.IssuingCountry,
            [HttpFacts.DocumentExpiresOn] = package.Document.ExpiresOn.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
        };
        return all;
    }

    private async Task<bool> RunActivityAsync(Run run, WorkflowStep step, WorkflowBranch? branch, CancellationToken cancellationToken)
    {
        var (application, package) = (run.Application, run.Package);
        string outcome;
        string? detail = null;
        if (run.Instance.ChecksAgain && WorkflowRerun.Skips(step.ActivityName))
        {
            await LogAsync(run.Instance, step, ActivityResults.Skipped, "the checks run again without asking or charging the traveller; the earlier result stands", cancellationToken);
            return false;
        }

        switch (step.ActivityName)
        {
            case WorkflowActivities.Screening:
                var (screeningCheck, hits) = await screening.RunAsync(application, package, cancellationToken);
                outcome = screeningCheck.Status == CheckStatus.Completed ? screeningCheck.ResultCode : "unavailable";
                detail = hits.Count == 0 ? null : $"{hits.Count} hit(s)";
                break;

            case WorkflowActivities.Sltd:
                var result = await sltd.CheckAsync(new DocumentCheckRequest(package.Document.IssuingCountry, package.Document.DocumentType, package.Document.Number), cancellationToken);
                await unitOfWork.Session.SaveAsync(ExternalCheck.Create(Guid.CreateVersion7(), application.Id, result.CheckKind, result.Status, "node-sltd", result.Reference, result.ResultCode, null, timeProvider.GetUtcNow()), cancellationToken);
                outcome = result.Status == CheckStatus.Completed ? result.ResultCode : "unavailable";
                break;

            case WorkflowActivities.ChipVerification:
                (outcome, detail) = ReverifyChip(package.Document) switch
                {
                    "passed" => (ActivityResults.Passed, "Passive Authentication re-verified by this destination"),
                    "failed" => (ActivityResults.Failed, "Passive Authentication failed at this destination"),
                    "inconclusive" => (ActivityResults.Review, "trust material or CRL not current; an officer must examine the chip evidence"),
                    _ => (ActivityResults.Review, $"no chip evidence disclosed (chip status {package.Document.ChipStatus})"),
                };
                await RecordAsync(application, WorkflowActivities.ChipVerification, CheckStatus.Completed, outcome, detail, cancellationToken);
                break;

            case WorkflowActivities.IdentityEvidence:
                (outcome, detail) = IdentityEvidence(package.Evidence);
                await RecordAsync(application, WorkflowActivities.IdentityEvidence, CheckStatus.Completed, outcome, detail, cancellationToken);
                break;

            case WorkflowActivities.FinancialEvidence:
                (outcome, detail) = package.Financial switch
                {
                    null or { AverageBalance: null } => (ActivityResults.Review, "no financial evidence was disclosed"),
                    { Issues.Count: > 0 } f => (ActivityResults.Review, $"validation issues: {string.Join(", ", f.Issues)}"),
                    { SourceVerified: true } => (ActivityResults.Passed, "verified source, no validation issue"),
                    _ => (ActivityResults.Passed, "document evidence without validation issues; authenticity is not established by OCR (FR-FIN-010)"),
                };
                await RecordAsync(application, WorkflowActivities.FinancialEvidence, CheckStatus.Completed, outcome, detail, cancellationToken);
                break;

            case WorkflowActivities.RiskAssessment:
                // ADR-049 decision 5: assessed again with what the earlier steps found; the level only routes the case.
                // ADR-069: a step may name a library matrix (copied in at submission; looked up when the step has no copy).
                var riskFacts = await facts.ForAsync(application, run.Package, run.Instance, cancellationToken);
                Core.Services.Assessments.RiskResult? assessed;
                string used;
                if (step.RiskMatrix is { } matrixCode)
                {
                    var named = step.RiskSnapshot is { } snapshot && step.RiskMatrixVersion is { } pinned ? (pinned, snapshot) : await riskMatrices.PublishedAsync(matrixCode, step.RiskMatrixVersion, cancellationToken);
                    if (named is { } found)
                    {
                        assessed = risk.Assess(application, riskFacts, found.Item2, matrixCode, found.Item1);
                        used = Core.Services.Assessments.RiskMatrices.Label(matrixCode, found.Item1);
                    }
                    else
                    {
                        // Never stops the case: the default matrix runs and the step says why.
                        assessed = await risk.AssessAsync(application, riskFacts, cancellationToken);
                        used = $"{Core.Services.Assessments.RiskMatrices.Default} (matrix {matrixCode} is not published)";
                    }
                }
                else
                {
                    assessed = await risk.AssessAsync(application, riskFacts, cancellationToken);
                    used = Core.Services.Assessments.RiskMatrices.Default;
                }

                outcome = ActivityResults.Passed;
                detail = assessed is null ? "this country has no risk rules" : $"{used}: {assessed.Level}, likelihood {assessed.Likelihood}, severity {assessed.Severity}" + (assessed.Matched.Count == 0 ? string.Empty : $" ({string.Join(", ", assessed.Matched.Select(m => m.Name))})");
                await RecordAsync(application, WorkflowActivities.RiskAssessment, CheckStatus.Completed, outcome, detail, cancellationToken);
                break;

            case LegacyHomeAttestation:
                // OP item 25: home-country attestations were removed; a workflow published before keeps running.
                outcome = ActivityResults.Skipped;
                detail = "home-country attestations were removed; the package carries the first approval where the service uses it";
                await RecordAsync(application, LegacyHomeAttestation, CheckStatus.Completed, outcome, detail, cancellationToken);
                break;

            case WorkflowActivities.Payment:
                var (quote, due) = await fees.OpenAsync(application, run.Product, run.Definition, Actor, cancellationToken);
                if (due)
                {
                    await unitOfWork.Session.SaveAsync(WorkflowWait.Create(Guid.CreateVersion7(), run.Instance.Id, application.Id, branch?.Id, step.Id, WorkflowWaitKind.Event, SystemEvents.PaymentConfirmed, null, timeProvider.GetUtcNow()), cancellationToken);
                    await LogAsync(run.Instance, step, "waiting", $"{quote.Total} {quote.Currency} due", cancellationToken);
                    return true;
                }

                outcome = ActivityResults.Passed;
                detail = application.PrepaidJson is not null && quote.Total > 0 ? "paid to the first approving country" : "no fee due";
                await RecordAsync(application, WorkflowActivities.Payment, CheckStatus.Completed, outcome, detail, cancellationToken);
                break;

            case WorkflowActivities.DestinationIdentity:
                if (await destinationIdentity.StartAsync(application, package, cancellationToken))
                {
                    await unitOfWork.Session.SaveAsync(WorkflowWait.Create(Guid.CreateVersion7(), run.Instance.Id, application.Id, branch?.Id, step.Id, WorkflowWaitKind.Event, SystemEvents.IdentityVerified, null, timeProvider.GetUtcNow()), cancellationToken);
                    await LogAsync(run.Instance, step, "waiting", "the traveller completes the destination's identity session", cancellationToken);
                    return true;
                }

                outcome = "unavailable";
                detail = "the identity provider could not be reached; an officer decides";
                break;

            case WorkflowActivities.ConsultIssuer:
                if (await trips.ConsultIssuerAsync(application, run.Instance, cancellationToken))
                {
                    var now = timeProvider.GetUtcNow();
                    await unitOfWork.Session.SaveAsync(WorkflowWait.Create(Guid.CreateVersion7(), run.Instance.Id, application.Id, branch?.Id, step.Id, WorkflowWaitKind.Event, SystemEvents.IssuerAnswered, now.Add(SvcTripChecks.IssuerTimeout), now), cancellationToken);
                    await LogAsync(run.Instance, step, "waiting", $"{application.HomeDeployment} re-confirms the record", cancellationToken);
                    return true;
                }

                outcome = "unavailable";
                detail = "no instrument allows consulting the traveller's home country for a trip";
                break;

            case WorkflowActivities.CardIssuance:
                (outcome, detail) = await CardIssuanceAsync(application, cancellationToken);
                await RecordAsync(application, WorkflowActivities.CardIssuance, CheckStatus.Completed, outcome, detail, cancellationToken);
                break;

            case WorkflowActivities.RequestInformation when step.Request is { } request:
                {
                    // OP item 28: a Document or Additional information catalogue activity asks the traveller; the run waits.
                    var now = timeProvider.GetUtcNow();
                    var asked = InformationRequest.Create(Guid.CreateVersion7(), application.Id, request.Text() is { Length: > 2000 } text ? text[..2000] : request.Text(), Actor, now, now.AddDays(request.RespondWithinDays));
                    // O37: the documents to upload and the form to fill in travel with the question; the form is copied as it is now.
                    var form = await forms.InformationFormAsync(request.FormCode, run.Definition, cancellationToken);
                    asked.DocumentsJson = request.Documents is { Count: > 0 } documents ? JsonSerializer.Serialize(documents, ProductDefinition.JsonOptions) : null;
                    asked.FormJson = form is null ? null : JsonSerializer.Serialize(form, ProductDefinition.JsonOptions);
                    await unitOfWork.Session.SaveAsync(asked, cancellationToken);
                    await caseStatus.MoveAsync(application, ApplicationStatus.InformationRequested, Actor, $"information requested by step {step.Id}", cancellationToken, new StatusExtras(
                        NextAction: "Answer the destination's question",
                        InformationRequest: InformationRequests.View(asked)));
                    await unitOfWork.Session.SaveAsync(WorkflowWait.Create(Guid.CreateVersion7(), run.Instance.Id, application.Id, branch?.Id, step.Id, WorkflowWaitKind.Event, SystemEvents.InformationProvided, asked.RespondBy, now), cancellationToken);
                    await LogAsync(run.Instance, step, "waiting", $"the traveller answers by {asked.RespondBy:yyyy-MM-dd}", cancellationToken);
                    return true;
                }

            default:
                outcome = "unavailable";
                detail = $"unknown activity {step.ActivityName}";
                break;
        }

        await LogAsync(run.Instance, step, outcome, branch is null ? detail : $"branch {branch.StartStepId}: {detail}", cancellationToken);
        return false;
    }

    /// <summary>
    /// ADR-035: after a grant, asks the traveller's home service to put this authorisation on the traveller's card.
    /// Never waits and never changes the decision; without an active authorisation the step is skipped.
    /// </summary>
    private async Task<(string Outcome, string Detail)> CardIssuanceAsync(DestinationApplication application, CancellationToken cancellationToken)
    {
        var granted = await unitOfWork.Session.Query<Authorisation>()
            .Where(a => a.ApplicationId == application.Id && a.Status == AuthorisationStatus.Active)
            .OrderByDescending(a => a.IssuedAt)
            .FirstOrDefaultAsync(cancellationToken);
        if (granted is null)
        {
            return (ActivityResults.Skipped, "no active authorisation; nothing to put on a card");
        }

        await unitOfWork.Session.EnqueueAsync(application.HomeDeployment, MessageTypes.CardIssuanceRequested, MessagePurposes.StatusNotification, application.HomeDraftId.ToString(),
            new CardIssuanceRequestedV1(application.HomeDraftId, application.CountryCode, granted.AuthorisationNumber, granted.ValidUntil), timeProvider.GetUtcNow(), cancellationToken);
        return (ActivityResults.Requested, $"card issuance asked of {application.HomeDeployment} for {granted.AuthorisationNumber}");
    }

    /// <summary>
    /// The identity and biometric evidence the traveller disclosed: any failure fails, anything not
    /// passed (inconclusive, unavailable) or a missing face match goes to an officer. Checks the provider
    /// did not perform (NotChecked) are neither passed nor failed.
    /// </summary>
    private static (string Outcome, string Detail) IdentityEvidence(IReadOnlyList<EvidenceSummary> evidence)
    {
        var reported = evidence.Where(e => e.Outcome != nameof(EvidenceOutcome.NotChecked)).ToList();
        if (reported.FirstOrDefault(e => e.Outcome == nameof(EvidenceOutcome.Failed)) is { } failed)
        {
            return (ActivityResults.Failed, $"{failed.Kind} failed");
        }

        if (reported.FirstOrDefault(e => e.Outcome != nameof(EvidenceOutcome.Passed)) is { } open)
        {
            return (ActivityResults.Review, $"{open.Kind} {open.Outcome}");
        }

        if (!reported.Any(e => e.Kind == nameof(EvidenceKind.FaceMatch)))
        {
            return (ActivityResults.Review, "no face match was disclosed");
        }

        return (ActivityResults.Passed, string.Join(", ", reported.Select(e => e.Kind).Distinct(StringComparer.Ordinal)) + " passed");
    }

    /// <summary>The activity code of the removed home-country attestation (ADR-028), still met in older published workflows.</summary>
    private const string LegacyHomeAttestation = "homeAttestation";

    private Task RecordAsync(DestinationApplication application, string activity, CheckStatus status, string result, string? detail, CancellationToken cancellationToken) =>
        unitOfWork.Session.SaveAsync(ExternalCheck.Create(Guid.CreateVersion7(), application.Id, activity, status, "node", null, result, detail, timeProvider.GetUtcNow()), cancellationToken);

    private Task EnqueueAdvanceAsync(DestinationApplication application, CancellationToken cancellationToken) =>
        unitOfWork.Session.EnqueueAsync(OutboxMessageLocal, MessageTypes.WorkflowAdvance, MessagePurposes.ApplicationProcessing, application.HomeDraftId.ToString(), new WorkflowAdvanceV1(application.Id), timeProvider.GetUtcNow(), cancellationToken);

    /// <summary>
    /// ADR-038 C6: the decisions the officer may take now, from the outcomes of the human task the run waits at.
    /// Null when the run is not at a human task (reconsideration, legacy cases): then every decision stays possible.
    /// </summary>
    public async Task<IReadOnlyList<string>?> AllowedOutcomesAsync(DestinationApplication application, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var instance = await session.Query<WorkflowInstance>().SingleOrDefaultAsync(i => i.ApplicationId == application.Id, cancellationToken);
        if (instance is not { Status: WorkflowStatus.WaitingHuman })
        {
            return null;
        }

        var product = await session.GetAsync<ProductVersion>(instance.ProductVersionId, cancellationToken);
        var step = ProductDefinition.Parse(product.DefinitionJson).WorkflowFor(instance).Steps.FirstOrDefault(s => s.Id == instance.CurrentStepId);
        if (step is not { Type: StepTypes.HumanTask } || step.Outcomes is not { Count: > 0 })
        {
            return null;
        }

        return WorkflowBranching.AllowedOutcomes(step, await facts.ForAsync(application, caseStatus.ReadPackage(application), instance, cancellationToken));
    }

    /// <summary>Refuses a decision the human task does not allow (ADR-038 C6); audited by the caller's error path.</summary>
    public async Task RequireOutcomeAsync(DestinationApplication application, string outcome, CancellationToken cancellationToken)
    {
        if (await AllowedOutcomesAsync(application, cancellationToken) is { } allowed && !allowed.Contains(outcome))
        {
            throw ServiceProblemException.Conflict("outcome-not-allowed", $"this step allows {string.Join(", ", allowed)}; '{outcome}' is not one of them");
        }
    }

    /// <summary>Called when the human task's decision is recorded: the run moves past the task and finishes.</summary>
    public async Task CompleteHumanTaskAsync(Guid applicationId, string outcome, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var instance = await session.Query<WorkflowInstance>().SingleOrDefaultAsync(i => i.ApplicationId == applicationId, cancellationToken);
        if (instance is null)
        {
            return;
        }

        var product = await session.GetAsync<ProductVersion>(instance.ProductVersionId, cancellationToken);
        var step = ProductDefinition.Parse(product.DefinitionJson).WorkflowFor(instance).Get(instance.CurrentStepId);
        await LogAsync(instance, step, outcome, null, cancellationToken);
        instance.ChecksAgain = false;
        if (instance.Status == WorkflowStatus.Terminated)
        {
            // ADR-045: the decision of a terminated run is a manual one; no later step runs.
            return;
        }

        instance.CurrentStepId = step.Next ?? instance.CurrentStepId;
        instance.UpdatedAt = timeProvider.GetUtcNow();
        var next = step.Next is null ? null : ProductDefinition.Parse(product.DefinitionJson).WorkflowFor(instance).Get(step.Next);
        if (next is null || next.Type == StepTypes.End)
        {
            instance.Status = WorkflowStatus.Completed;
            return;
        }

        // ADR-035: steps after the decision (such as card issuance) run; the run ends at its end step.
        instance.Status = WorkflowStatus.Running;
        var application = await session.GetAsync<DestinationApplication>(applicationId, cancellationToken);
        await EnqueueAdvanceAsync(application, cancellationToken);
    }

    /// <summary>Re-opens the human task after the applicant answered a request for information.</summary>
    public async Task ReopenHumanTaskAsync(DestinationApplication application, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var instance = await session.Query<WorkflowInstance>().SingleAsync(i => i.ApplicationId == application.Id, cancellationToken);
        var product = await session.GetAsync<ProductVersion>(instance.ProductVersionId, cancellationToken);
        var step = ProductDefinition.Parse(product.DefinitionJson).WorkflowFor(instance).Get(instance.CurrentStepId);
        await CaseClaims.OpenAsync(session, ReviewTask.Create(Guid.CreateVersion7(), application.Id, instance.Id, step.Id, step.Role ?? "officer", timeProvider.GetUtcNow()), timeProvider.GetUtcNow(), cancellationToken);
        instance.Status = WorkflowStatus.WaitingHuman;
        await LogAsync(instance, step, "reopened", "applicant answered the request for information", cancellationToken);
    }

    private async Task OpenReviewTaskAsync(DestinationApplication application, WorkflowInstance instance, WorkflowStep step, CancellationToken cancellationToken)
    {
        var task = ReviewTask.Create(Guid.CreateVersion7(), application.Id, instance.Id, step.Id, step.Role!, timeProvider.GetUtcNow());
        var hours = step.DueHours ?? (await settings.ActiveAsync(cancellationToken)).Body.CaseHandling?.DefaultDueHours;
        task.DueAt = hours is { } h ? timeProvider.GetUtcNow().AddHours(h) : null;
        await CaseClaims.OpenAsync(unitOfWork.Session, task, timeProvider.GetUtcNow(), cancellationToken);
        instance.CurrentStepId = step.Id;
        instance.Status = WorkflowStatus.WaitingHuman;
        instance.UpdatedAt = timeProvider.GetUtcNow();
        await LogAsync(instance, step, "waiting", $"task for role {step.Role}", cancellationToken);
        await caseStatus.MoveAsync(application, ApplicationStatus.UnderReview, Actor, "human review", cancellationToken);
    }

    /// <summary>FR-ID-016: the destination re-runs Passive Authentication on the disclosed SOD and DG1 itself.</summary>
    private string? ReverifyChip(DocumentData document)
    {
        if (document.Chip is not { } chip)
        {
            return null;
        }

        var material = ChipTrustMaterial.From(chip.TrustAnchors);
        try
        {
            var groups = chip.Dg1 is null ? new Dictionary<int, byte[]>() : new Dictionary<int, byte[]> { [1] = Convert.FromBase64String(chip.Dg1) };
            return PassiveAuthenticator.Verify(Convert.FromBase64String(chip.Sod), groups, material, timeProvider.GetUtcNow(), document.Number).Outcome switch
            {
                PassiveAuthenticationOutcome.Passed => "passed",
                PassiveAuthenticationOutcome.Failed => "failed",
                _ => "inconclusive",
            };
        }
        catch (FormatException)
        {
            return "failed";
        }
        finally
        {
            foreach (var item in material)
            {
                item.Certificate.Dispose();
            }
        }
    }

    private sealed record PolicyRound(int Round, IReadOnlyList<FindingResult> Findings);

    private async Task<PolicyRound> EvaluateAsync(DestinationApplication application, ProductVersion product, ProductDefinition definition, SubmissionPackageV1 package, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var checks = (await session.Query<ExternalCheck>().Where(c => c.ApplicationId == application.Id).OrderBy(c => c.CompletedAt).ToListAsync(cancellationToken))
            .Select(c => new CheckResult(c.CheckKind, c.Status, c.ResultCode, c.ProviderReference)).ToList();
        var findings = PolicyEvaluator.Evaluate(definition.Rules, new AssessmentInput(package, checks, definition.MaxStayDays, timeProvider.GetUtcNow(), ReverifyChip(package.Document)));
        var previous = await session.Query<AssessmentFinding>().Where(f => f.ApplicationId == application.Id).Select(f => (int?)f.Round).MaxAsync(cancellationToken);
        var round = (previous ?? 0) + 1;
        var now = timeProvider.GetUtcNow();
        foreach (var finding in findings)
        {
            await session.SaveAsync(AssessmentFinding.Create(Guid.CreateVersion7(), application.Id, round, finding.Dimension, finding.RuleId, finding.Outcome, finding.Explanation, finding.EvidenceRef, product.VersionNumber, now), cancellationToken);
        }

        return new PolicyRound(round, findings);
    }

    private async Task<IReadOnlyList<FindingOutcome>> LatestOutcomesAsync(Guid applicationId, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var round = await session.Query<AssessmentFinding>().Where(f => f.ApplicationId == applicationId).Select(f => (int?)f.Round).MaxAsync(cancellationToken);
        if (round is null)
        {
            return [];
        }

        return await session.Query<AssessmentFinding>().Where(f => f.ApplicationId == applicationId && f.Round == round).Select(f => f.Outcome).ToListAsync(cancellationToken);
    }

    private Task LogAsync(WorkflowInstance instance, WorkflowStep step, string outcome, string? detail, CancellationToken cancellationToken) =>
        unitOfWork.Session.SaveAsync(WorkflowStepLog.Create(Guid.CreateVersion7(), instance.Id, step.Id, step.Type, outcome, detail, timeProvider.GetUtcNow()), cancellationToken);

    private const string OutboxMessageLocal = OutboxMessage.LocalRecipient;
}
