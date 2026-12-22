using NHibernate;
using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Catalogue;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Assessments;
using Vnti.Infra.Services.Audit;
using Vnti.Infra.Services.Authorisations;
using Vnti.Infra.Services.Exchange;
using Vnti.Infra.Services.Integrations;
using Vnti.Infra.Services.Movement;
using Vnti.Infra.Services.Payments;
using Vnti.Infra.Services.Reporting;
using Vnti.Infra.Services.Trips;
using Vnti.Infra.Services.Wallet;
using Vnti.Infra.Services.Workflow;
using Vnti.Infra.Settings;

namespace Vnti.Infra.Services.Scheduling;

/// <summary>
/// Timed work of a National Node. Each method handles one item in the caller's transaction, so a
/// failure affects only that item; the worker lists due items first and runs each in its own scope.
/// </summary>
public sealed class SvcScheduledJobs(
    UnitOfWork unitOfWork,
    SvcAudit audit,
    SvcCaseStatus caseStatus,
    SvcWorkflowRuntime workflow,
    SvcAuthorisations authorisations,
    SvcScreening screening,
    SvcMovement movement,
    SvcCaseRetention retention,
    SvcBorderWriteBack border,
    SvcNationalAuthorisation national,
    Trips.SvcEntryRights entryRights,
    SvcPayments payments,
    TimeProvider timeProvider)
{
    /// <summary>Border write-back retries (FR-INT-002) run in the same scheduled pass.</summary>
    public SvcBorderWriteBack Border => border;

    /// <summary>National ETA or eVisa registration retries (ADR-033 R2) run in the same scheduled pass.</summary>
    public SvcNationalAuthorisation National => national;

    public Trips.SvcEntryRights EntryRights => entryRights;

    /// <summary>Retention (FR-AUD-004) runs in the same scheduled pass.</summary>
    public SvcCaseRetention Retention => retention;

    /// <summary>Movement reconciliation (FR-MOV-008) runs in the same scheduled pass.</summary>
    public SvcMovement Movement => movement;

    /// <summary>Workflow timers and wait timeouts (ADR-007) run in the same scheduled pass.</summary>
    public SvcWorkflowRuntime Workflow => workflow;

    /// <summary>ADR-049: refunds of shares collected for other countries.</summary>
    public SvcPayments Payments => payments;

    public const string Actor = "scheduler";
    private const int Batch = 50;

    public async Task<IReadOnlyList<Guid>> DueInformationRequestsAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        return await unitOfWork.Session.Query<InformationRequest>()
            .Where(r => r.Status == InformationRequestStatus.Open && r.RespondBy < now)
            .OrderBy(r => r.RespondBy).Select(r => r.Id).Take(Batch).ToListAsync(cancellationToken);
    }

    /// <summary>An unanswered request for information expires; the case returns to the officer, never to a refusal.</summary>
    public async Task ExpireInformationRequestAsync(Guid requestId, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var request = await session.GetAsync<InformationRequest>(requestId, LockMode.Upgrade, cancellationToken);
        if (request is null || request.Status != InformationRequestStatus.Open || request.RespondBy >= timeProvider.GetUtcNow())
        {
            return;
        }

        // OP item 28: a request the run made itself ends with the run's own wait (it records the result and continues).
        if (await workflow.WaitsForInformationAsync(request.ApplicationId, cancellationToken))
        {
            return;
        }

        request.Status = InformationRequestStatus.Expired;
        var application = await session.GetAsync<DestinationApplication>(request.ApplicationId, LockMode.Upgrade, cancellationToken);
        if (application.Status == ApplicationStatus.InformationRequested)
        {
            await caseStatus.MoveAsync(application, ApplicationStatus.UnderReview, Actor, "no answer by the deadline; back to the officer", cancellationToken);
            await workflow.ReopenHumanTaskAsync(application, cancellationToken);
        }

        await audit.AppendAsync(session, new AuditEntry(Actor, "information-request.expired", AuditOutcomes.Succeeded, TargetType: nameof(DestinationApplication), TargetId: application.Id.ToString()), cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> DueExpiriesAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        return await unitOfWork.Session.Query<Authorisation>()
            .Where(a => a.ValidUntil < now && a.Status != AuthorisationStatus.Expired && a.Status != AuthorisationStatus.Revoked)
            .OrderBy(a => a.ValidUntil).Select(a => a.Id).Take(Batch).ToListAsync(cancellationToken);
    }

    public Task ExpireAuthorisationAsync(Guid authorisationId, CancellationToken cancellationToken) =>
        authorisations.ExpireAsync(authorisationId, cancellationToken);

    /// <summary>OP item 23: suspensions whose chosen end day is over.</summary>
    public Task<IReadOnlyList<Guid>> DueReinstatementsAsync(CancellationToken cancellationToken) =>
        authorisations.DueReinstatementsAsync(Batch, cancellationToken);

    public Task ReinstateAuthorisationAsync(Guid authorisationId, CancellationToken cancellationToken) =>
        authorisations.ReinstateDueAsync(authorisationId, cancellationToken);

    /// <summary>Active authorisations whose product asks for re-screening and whose last completed screening is older than that.</summary>
    public async Task<IReadOnlyList<Guid>> DueRescreeningsAsync(CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var now = timeProvider.GetUtcNow();
        var active = await session.Query<Authorisation>().Where(a => a.Status == AuthorisationStatus.Active && a.ValidUntil > now)
            .Select(a => new { a.Id, a.ApplicationId }).ToListAsync(cancellationToken);
        if (active.Count == 0)
        {
            return [];
        }

        var applicationIds = active.Select(a => a.ApplicationId).ToList();
        var productOf = await session.Query<DestinationApplication>().Where(a => applicationIds.Contains(a.Id))
            .Select(a => new { a.Id, a.ProductVersionId }).ToListAsync(cancellationToken);
        var productIds = productOf.Select(p => p.ProductVersionId).Distinct().ToList();
        var intervals = (await session.Query<ProductVersion>().Where(p => productIds.Contains(p.Id)).ToListAsync(cancellationToken))
            .Select(p => (p.Id, Days: ProductDefinition.Parse(p.DefinitionJson).RescreeningDays))
            .Where(p => p.Days is not null)
            .ToDictionary(p => p.Id, p => p.Days!.Value);
        if (intervals.Count == 0)
        {
            return [];
        }

        var lastScreened = (await session.Query<ExternalCheck>()
                .Where(c => applicationIds.Contains(c.ApplicationId) && c.CheckKind == CheckKinds.Screening && c.Status == CheckStatus.Completed)
                .Select(c => new { c.ApplicationId, c.CompletedAt }).ToListAsync(cancellationToken))
            .GroupBy(c => c.ApplicationId).ToDictionary(g => g.Key, g => g.Max(c => c.CompletedAt));

        var due = new List<Guid>();
        foreach (var a in active)
        {
            var product = productOf.First(p => p.Id == a.ApplicationId).ProductVersionId;
            if (intervals.TryGetValue(product, out var days)
                && (!lastScreened.TryGetValue(a.ApplicationId, out var last) || now - last >= TimeSpan.FromDays(days)))
            {
                due.Add(a.Id);
            }
        }

        return due.Take(Batch).ToList();
    }

    /// <summary>
    /// Re-screens one active authorisation (FR-SEC-010). A new or changed hit opens an officer review
    /// task; the authorisation is never suspended, revoked or annulled by this job.
    /// </summary>
    public async Task RescreenAsync(Guid authorisationId, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var authorisation = await session.GetAsync<Authorisation>(authorisationId, cancellationToken);
        if (authorisation is null || authorisation.Status != AuthorisationStatus.Active)
        {
            return;
        }

        var application = await session.GetAsync<DestinationApplication>(authorisation.ApplicationId, LockMode.Upgrade, cancellationToken);
        var (check, hits) = await screening.RunAsync(application, caseStatus.ReadPackage(application), cancellationToken);
        if (check.Status != CheckStatus.Completed)
        {
            await audit.AppendAsync(session, new AuditEntry(Actor, "rescreening.unavailable", AuditOutcomes.Failed, TargetType: nameof(Authorisation), TargetId: authorisation.Id.ToString(), Reason: "screening unavailable; retried on the next run"), cancellationToken);
            return;
        }

        var changed = hits;
        if (changed.Count == 0)
        {
            await audit.AppendAsync(session, new AuditEntry(Actor, "rescreening.completed", AuditOutcomes.Succeeded, TargetType: nameof(Authorisation), TargetId: authorisation.Id.ToString(), Reason: $"result {check.ResultCode}; no new or changed match"), cancellationToken);
            return;
        }

        var openTask = await session.Query<ReviewTask>().AnyAsync(t => t.ApplicationId == application.Id && t.StepId == SvcScreening.RescreeningStep && (t.Status == ReviewTaskStatus.Open || t.Status == ReviewTaskStatus.Claimed), cancellationToken);
        if (!openTask)
        {
            var instance = await session.Query<WorkflowInstance>().SingleAsync(i => i.ApplicationId == application.Id, cancellationToken);
            await session.SaveAsync(ReviewTask.Create(Guid.CreateVersion7(), application.Id, instance.Id, SvcScreening.RescreeningStep, Core.Services.Security.Roles.Officer, timeProvider.GetUtcNow()), cancellationToken);
        }

        await audit.AppendAsync(session, new AuditEntry(Actor, "rescreening.review-opened", AuditOutcomes.Succeeded, TargetType: nameof(Authorisation), TargetId: authorisation.Id.ToString(), Reason: $"{changed.Count} new or changed hit(s); authorisation unchanged until an officer acts"), cancellationToken);
    }
}
