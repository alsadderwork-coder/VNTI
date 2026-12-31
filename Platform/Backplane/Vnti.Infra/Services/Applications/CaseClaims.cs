using NHibernate;
using NHibernate.Linq;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Core.Services.Security;
using Vnti.Infra.Services.Assessments;
using Vnti.Infra.Services.Authorisations;

namespace Vnti.Infra.Services.Applications;

/// <summary>
/// ADR-085 (Ahmad, 29 December 2026): every action on a case needs the case claimed by the person acting, whatever their
/// role. A claim covers the case: every open task on it that the person may take. A case with no open task (a run that
/// waits or failed, a refusal while information is requested) is claimed through a <see cref="ControlStep"/> task, which
/// exists only while the claim does.
/// </summary>
internal static class CaseClaims
{
    /// <summary>The task that carries a claim on a case no other task is open on. It is never offered in the queue.</summary>
    public const string ControlStep = "case-control";

    /// <summary>ADR-063: a trip the workflow held for an officer.</summary>
    public const string TripReviewStep = "trip-review";

    /// <summary>Tasks beside the run's own human task: they do not stand for the decision on the application.</summary>
    private static readonly string[] SideSteps = [ControlStep, TripReviewStep, SvcScreening.RescreeningStep, SvcAuthorisations.EmployerChangeStep];

    /// <summary>The run's own human task, or the task that only carries a claim.</summary>
    public static bool OfTheRun(ReviewTask task) => task.StepId == ControlStep || !SideSteps.Contains(task.StepId);

    /// <summary>The case's open tasks, the one that carries the decision first.</summary>
    public static async Task<IReadOnlyList<ReviewTask>> OpenTasksAsync(ISession session, Guid applicationId, CancellationToken cancellationToken) =>
        [.. (await session.Query<ReviewTask>().Where(t => t.ApplicationId == applicationId && (t.Status == ReviewTaskStatus.Open || t.Status == ReviewTaskStatus.Claimed)).ToListAsync(cancellationToken))
            .OrderBy(t => SideSteps.Contains(t.StepId)).ThenBy(t => t.StepId == ControlStep).ThenBy(t => t.CreatedAt).ThenBy(t => t.Id)];

    /// <summary>The task shown for the case: the one that carries the decision, or the first side task.</summary>
    public static ReviewTask? Shown(IEnumerable<ReviewTask> tasks) =>
        tasks.OrderBy(t => SideSteps.Contains(t.StepId)).ThenBy(t => t.StepId == ControlStep).ThenBy(t => t.CreatedAt).ThenBy(t => t.Id).FirstOrDefault();

    /// <summary>
    /// The task the person acts under; refuses anyone who has not claimed the case. For a <paramref name="decision"/> on the
    /// application it must be the run's own human task when one is open, so a claim on a side task never decides it.
    /// </summary>
    public static async Task<ReviewTask> RequireAsync(ISession session, Guid applicationId, string actor, DateTimeOffset now, CancellationToken cancellationToken, bool decision = false)
    {
        var open = await OpenTasksAsync(session, applicationId, cancellationToken);
        var concerned = decision && open.Any(t => !SideSteps.Contains(t.StepId)) ? [.. open.Where(t => !SideSteps.Contains(t.StepId))] : open;
        var mine = concerned.FirstOrDefault(t => t.Status == ReviewTaskStatus.Claimed && t.ClaimedBy == actor);
        if (mine is not null)
        {
            foreach (var task in open.Where(t => t.Status == ReviewTaskStatus.Claimed && t.ClaimedBy == actor))
            {
                // ADR-092: something is done on the case now, so opening another one no longer lets go of it.
                task.LastActivityAt = now;
                task.OpenedOnly = false;
            }

            return mine;
        }

        throw concerned.Any(t => t.Status == ReviewTaskStatus.Claimed)
            ? ServiceProblemException.Conflict("claimed", "another officer has claimed this case")
            : ServiceProblemException.Conflict("claim-first", "claim the case before acting on it");
    }

    /// <summary>
    /// Opens a task on a case. When somebody already holds the case, an officer task joins their claim; the task that only
    /// carried the claim ends.
    /// </summary>
    public static async Task OpenAsync(ISession session, ReviewTask task, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var open = await OpenTasksAsync(session, task.ApplicationId, cancellationToken);
        var held = open.FirstOrDefault(t => t.Status == ReviewTaskStatus.Claimed);
        if (held is not null && (task.RequiredRole == Roles.Officer || task.RequiredRole == held.RequiredRole))
        {
            Claim(task, held.ClaimedBy!, now, held.OpenedOnly);
        }

        EndControl(open, now);
        await session.SaveAsync(task, cancellationToken);
    }

    public static void Claim(ReviewTask task, string actor, DateTimeOffset now, bool openedOnly = false)
    {
        task.ClaimedAt = task.ClaimedBy == actor ? task.ClaimedAt ?? now : now;
        task.Status = ReviewTaskStatus.Claimed;
        task.ClaimedBy = actor;
        task.LastActivityAt = now;
        task.OpenedOnly = openedOnly;
    }

    /// <summary>
    /// Notes that the officer looked at a case they hold, so the claim is not released as idle. Written past the entity and its
    /// version: a look must neither fail nor make the workflow's own change fail when both happen at once.
    /// </summary>
    public static Task<int> TouchAsync(ISession session, Guid applicationId, string actor, DateTimeOffset now, CancellationToken cancellationToken) =>
        session.CreateQuery("update ReviewTask t set t.LastActivityAt = :now where t.ApplicationId = :id and t.Status = :claimed and t.ClaimedBy = :actor")
            .SetParameter("now", now).SetParameter("id", applicationId).SetParameter("claimed", ReviewTaskStatus.Claimed).SetParameter("actor", actor)
            .ExecuteUpdateAsync(cancellationToken);

    /// <summary>ADR-092: work in progress on the page (typing). Past the entity and its version, like <see cref="TouchAsync"/>.</summary>
    public static Task<int> MarkWorkedOnAsync(ISession session, Guid applicationId, string actor, CancellationToken cancellationToken) =>
        session.CreateQuery("update ReviewTask t set t.OpenedOnly = false where t.ApplicationId = :id and t.Status = :claimed and t.ClaimedBy = :actor and t.OpenedOnly = true")
            .SetParameter("id", applicationId).SetParameter("claimed", ReviewTaskStatus.Claimed).SetParameter("actor", actor)
            .ExecuteUpdateAsync(cancellationToken);

    /// <summary>Takes the claim off a task: it is open for anyone again, or ends when it only carried the claim.</summary>
    public static void Release(ReviewTask task, DateTimeOffset now)
    {
        if (task.StepId == ControlStep)
        {
            Complete(task, now);
            return;
        }

        task.Status = ReviewTaskStatus.Open;
        task.ClaimedBy = null;
        task.ClaimedAt = null;
        task.LastActivityAt = null;
        task.OpenedOnly = false;
    }

    public static void Complete(ReviewTask task, DateTimeOffset now)
    {
        task.Status = ReviewTaskStatus.Completed;
        task.CompletedAt = now;
    }

    /// <summary>Ends the tasks of one step on the case, and the claim that stood without a task.</summary>
    public static async Task CompleteStepAsync(ISession session, Guid applicationId, string step, DateTimeOffset now, CancellationToken cancellationToken)
    {
        foreach (var task in (await OpenTasksAsync(session, applicationId, cancellationToken)).Where(t => t.StepId == step || t.StepId == ControlStep))
        {
            Complete(task, now);
        }
    }

    private static void EndControl(IEnumerable<ReviewTask> open, DateTimeOffset now)
    {
        foreach (var control in open.Where(t => t.StepId == ControlStep))
        {
            Complete(control, now);
        }
    }
}
