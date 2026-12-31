using NHibernate.Linq;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Core.Services.Catalogue;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Services.Applications;

namespace Vnti.Infra.Services.Workflow;

/// <summary>A page of results (ADR-038 C2): the items, the total and where the page sits.</summary>
public sealed record Paged<T>(IReadOnlyList<T> Items, int Total, int Page, int Size);

public static class Paging
{
    public const int MaxSize = 100;

    public static (int Page, int Size) Clamp(int? page, int? size) => (Math.Max(1, page ?? 1), Math.Clamp(size ?? 25, 1, MaxSize));
}

public sealed record RunFilter(string? ProductCode = null, WorkflowStatus? Status = null, string? Step = null, DateTimeOffset? From = null, DateTimeOffset? To = null, int? Page = null, int? Size = null);

/// <summary>One run in the list: case reference and product, never the applicant's identity.</summary>
public sealed record RunSummary(Guid Id, Guid ApplicationId, string ApplicationNumber, string ProductCode, int ProductVersion, WorkflowStatus Status, string CurrentStepId, DateTimeOffset StartedAt, DateTimeOffset UpdatedAt);

public sealed record RunStepView(string StepId, string StepType, string Outcome, string? Detail, DateTimeOffset OccurredAt);

public sealed record RunWaitView(string StepId, WorkflowWaitKind Kind, string? EventName, DateTimeOffset? DueAt, WorkflowWaitStatus Status, DateTimeOffset CreatedAt);

public sealed record RunDetail(RunSummary Run, IReadOnlyList<WorkflowStep> Workflow, IReadOnlyList<RunStepView> History, IReadOnlyList<RunWaitView> Waits, IReadOnlyDictionary<string, string> Facts);

/// <summary>
/// Workflow runs of this node (ADR-038 C9): a paged list and one run with its definition, so the portal can draw the
/// route over the canvas. Two queries per page (count and page) with a projection; no per-row lookups.
/// </summary>
public sealed class SvcWorkflowRuns(UnitOfWork unitOfWork, CaseAccess access)
{
    public async Task<Paged<RunSummary>> SearchAsync(RunFilter filter, CancellationToken cancellationToken)
    {
        var (page, size) = Paging.Clamp(filter.Page, filter.Size);
        var session = unitOfWork.Session;
        var query = from i in session.Query<WorkflowInstance>()
                    join a in access.Visible(session.Query<DestinationApplication>()) on i.ApplicationId equals a.Id
                    select new { i, a };
        if (!string.IsNullOrWhiteSpace(filter.ProductCode))
        {
            query = query.Where(x => x.a.ProductCode == filter.ProductCode);
        }

        if (filter.Status is { } status)
        {
            query = query.Where(x => x.i.Status == status);
        }

        if (!string.IsNullOrWhiteSpace(filter.Step))
        {
            query = query.Where(x => x.i.CurrentStepId == filter.Step);
        }

        if (filter.From is { } from)
        {
            query = query.Where(x => x.i.StartedAt >= from);
        }

        if (filter.To is { } to)
        {
            query = query.Where(x => x.i.StartedAt < to);
        }

        var total = await query.CountAsync(cancellationToken);
        var items = await query.OrderByDescending(x => x.i.UpdatedAt)
            .Skip((page - 1) * size).Take(size)
            .Select(x => new RunSummary(x.i.Id, x.a.Id, x.a.ApplicationNumber, x.a.ProductCode, x.a.ProductVersionNumber, x.i.Status, x.i.CurrentStepId, x.i.StartedAt, x.i.UpdatedAt))
            .ToListAsync(cancellationToken);
        return new Paged<RunSummary>(items, total, page, size);
    }

    public async Task<RunDetail> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var instance = await session.GetAsync<WorkflowInstance>(id, cancellationToken) ?? throw ServiceProblemException.NotFound("workflow run");
        var application = await session.GetAsync<DestinationApplication>(instance.ApplicationId, cancellationToken);
        access.Require(application.Nationality);
        var product = await session.GetAsync<ProductVersion>(instance.ProductVersionId, cancellationToken);
        var history = await session.Query<WorkflowStepLog>().Where(l => l.InstanceId == id).OrderBy(l => l.OccurredAt)
            .Select(l => new RunStepView(l.StepId, l.StepType, l.Outcome, l.Detail, l.OccurredAt)).ToListAsync(cancellationToken);
        var waits = await session.Query<WorkflowWait>().Where(w => w.InstanceId == id).OrderBy(w => w.CreatedAt)
            .Select(w => new RunWaitView(w.StepId, w.Kind, w.EventName, w.DueAt, w.Status, w.CreatedAt)).ToListAsync(cancellationToken);
        return new RunDetail(
            new RunSummary(instance.Id, application.Id, application.ApplicationNumber, application.ProductCode, application.ProductVersionNumber, instance.Status, instance.CurrentStepId, instance.StartedAt, instance.UpdatedAt),
            ProductDefinition.Parse(product.DefinitionJson).WorkflowFor(instance).Steps,
            history,
            waits,
            SvcWorkflowFacts.Saved(instance));
    }

    public async Task<Guid?> ForApplicationAsync(Guid applicationId, CancellationToken cancellationToken) =>
        await unitOfWork.Session.Query<WorkflowInstance>().Where(i => i.ApplicationId == applicationId).Select(i => (Guid?)i.Id).SingleOrDefaultAsync(cancellationToken);
}
