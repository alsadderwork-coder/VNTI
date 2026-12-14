using NHibernate;
using NHibernate.Linq;
using Vnti.Core.Domain.Applications;
using Vnti.Core.Domain.Assessments;
using Vnti.Core.Domain.Audit;
using Vnti.Core.Domain.Catalogue;
using Vnti.Core.Domain.Workflow;
using Vnti.Core.Services.Assessments;
using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Messaging;
using Vnti.Core.Services.Providers;
using Vnti.Infra.Audit;
using Vnti.Infra.Messaging;
using Vnti.Infra.Persistence;
using Vnti.Infra.Security.Chip;

namespace Vnti.Infra.Services.Node;

/// <summary>
/// VNTI-owned workflow runtime (ADR-007). Instances are persisted and pinned to the product version
/// they started on. A run advances step by step until it waits for a human or ends; each step is
/// logged. External calls that fail produce Unavailable results, which the policy reads as Unknown.
/// Automation may grant but never refuse: refusal is only possible through a human task.
/// </summary>
public sealed class SvcWorkflowRuntime(
    UnitOfWork unitOfWork,
    SvcAudit audit,
    SvcCaseStatus caseStatus,
    SvcAuthorisations authorisations,
    SvcScreening screening,
    ISltdProvider sltd,
    TimeProvider timeProvider)
{
    public const string Actor = "workflow";
    private const int MaxStepsPerRun = 100;

    public async Task StartAsync(DestinationApplication application, ProductVersion product, CancellationToken cancellationToken)
    {
        var definition = ProductDefinition.Parse(product.DefinitionJson);
        var now = timeProvider.GetUtcNow();
        var instance = WorkflowInstance.Create(Guid.CreateVersion7(), application.Id, product.Id, definition.Workflow.First.Id, now);
        await unitOfWork.Session.SaveAsync(instance, cancellationToken);
        await unitOfWork.Session.EnqueueAsync(OutboxMessageLocal, MessageTypes.WorkflowAdvance, MessagePurposes.ApplicationProcessing, application.HubDraftId.ToString(), new WorkflowAdvanceV1(application.Id), now, cancellationToken);
    }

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
        var package = caseStatus.ReadPackage(application);

        for (var i = 0; i < MaxStepsPerRun; i++)
        {
            var step = definition.Workflow.Get(instance.CurrentStepId);
            switch (step.Type)
            {
                case StepTypes.ExternalCheck:
                    if (step.Check == CheckKinds.Screening)
                    {
                        var (check, hits) = await screening.RunAsync(application, package, cancellationToken);
                        await LogAsync(instance, step, check.Status == CheckStatus.Completed ? check.ResultCode : "unavailable", hits.Count == 0 ? null : $"{hits.Count} hit(s)", cancellationToken);
                    }
                    else
                    {
                        var result = await sltd.CheckAsync(new DocumentCheckRequest(package.Document.IssuingCountry, package.Document.DocumentType, package.Document.Number), cancellationToken);
                        await session.SaveAsync(ExternalCheck.Create(Guid.CreateVersion7(), application.Id, result.CheckKind, result.Status, "node-sltd", result.Reference, result.ResultCode, null, timeProvider.GetUtcNow()), cancellationToken);
                        await LogAsync(instance, step, result.Status == CheckStatus.Completed ? result.ResultCode : "unavailable", null, cancellationToken);
                    }

                    instance.CurrentStepId = step.Next!;
                    break;

                case StepTypes.Policy:
                    var round = await EvaluateAsync(application, product, definition, package, cancellationToken);
                    await LogAsync(instance, step, $"round {round.Round}", string.Join(", ", round.Findings.GroupBy(f => f.Outcome).Select(g => $"{g.Key}: {g.Count()}")), cancellationToken);
                    instance.CurrentStepId = step.Next!;
                    break;

                case StepTypes.Branch:
                    var satisfied = PolicyEvaluator.AllSatisfied(await LatestOutcomesAsync(application.Id, cancellationToken));
                    await LogAsync(instance, step, satisfied ? "then" : "else", step.When, cancellationToken);
                    instance.CurrentStepId = satisfied ? step.Then! : step.Else!;
                    break;

                case StepTypes.HumanTask:
                    await OpenReviewTaskAsync(application, instance, step, cancellationToken);
                    return;

                case StepTypes.AutoGrant:
                    if (!PolicyEvaluator.AllSatisfied(await LatestOutcomesAsync(application.Id, cancellationToken)))
                    {
                        // Guard: a definition may route here wrongly; anything short of all Satisfied goes to a human.
                        await LogAsync(instance, step, "blocked", "not every finding is Satisfied; routed to human review", cancellationToken);
                        var human = definition.Workflow.Steps.First(s => s.Type == StepTypes.HumanTask);
                        instance.CurrentStepId = human.Id;
                        break;
                    }

                    await LogAsync(instance, step, "granted", null, cancellationToken);
                    await session.SaveAsync(Decision.Create(Guid.CreateVersion7(), application.Id, DecisionOutcome.Grant, automated: true, Actor, "all-findings-satisfied", "Every policy finding was Satisfied.", application.ProductVersionNumber, timeProvider.GetUtcNow()), cancellationToken);
                    await authorisations.GrantAsync(application, definition, package, Actor, "automated grant: every finding Satisfied", cancellationToken);
                    instance.CurrentStepId = step.Next!;
                    break;

                case StepTypes.End:
                    instance.Status = WorkflowStatus.Completed;
                    instance.UpdatedAt = timeProvider.GetUtcNow();
                    await LogAsync(instance, step, "completed", null, cancellationToken);
                    return;

                default:
                    instance.Status = WorkflowStatus.Failed;
                    await LogAsync(instance, step, "failed", $"unknown step type {step.Type}", cancellationToken);
                    return;
            }

            instance.UpdatedAt = timeProvider.GetUtcNow();
        }

        instance.Status = WorkflowStatus.Failed;
        await audit.AppendAsync(session, new AuditEntry(Actor, "workflow.step-limit", AuditOutcomes.Failed, TargetType: nameof(WorkflowInstance), TargetId: instance.Id.ToString()), cancellationToken);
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
        var step = ProductDefinition.Parse(product.DefinitionJson).Workflow.Get(instance.CurrentStepId);
        await LogAsync(instance, step, outcome, null, cancellationToken);
        instance.CurrentStepId = step.Next ?? instance.CurrentStepId;
        instance.Status = WorkflowStatus.Completed;
        instance.UpdatedAt = timeProvider.GetUtcNow();
    }

    /// <summary>Re-opens the human task after the applicant answered a request for information.</summary>
    public async Task ReopenHumanTaskAsync(DestinationApplication application, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var instance = await session.Query<WorkflowInstance>().SingleAsync(i => i.ApplicationId == application.Id, cancellationToken);
        var product = await session.GetAsync<ProductVersion>(instance.ProductVersionId, cancellationToken);
        var step = ProductDefinition.Parse(product.DefinitionJson).Workflow.Get(instance.CurrentStepId);
        await session.SaveAsync(ReviewTask.Create(Guid.CreateVersion7(), application.Id, instance.Id, step.Id, step.Role ?? "officer", timeProvider.GetUtcNow()), cancellationToken);
        instance.Status = WorkflowStatus.WaitingHuman;
        await LogAsync(instance, step, "reopened", "applicant answered the request for information", cancellationToken);
    }

    private async Task OpenReviewTaskAsync(DestinationApplication application, WorkflowInstance instance, WorkflowStep step, CancellationToken cancellationToken)
    {
        await unitOfWork.Session.SaveAsync(ReviewTask.Create(Guid.CreateVersion7(), application.Id, instance.Id, step.Id, step.Role!, timeProvider.GetUtcNow()), cancellationToken);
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

    private const string OutboxMessageLocal = Core.Domain.Messaging.OutboxMessage.LocalRecipient;
}
