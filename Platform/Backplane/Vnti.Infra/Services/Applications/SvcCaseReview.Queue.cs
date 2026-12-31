using NHibernate;
using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Core.Services.Applications;
using Vnti.Core.Services.Common;
using Vnti.Core.Services.Security;
using Vnti.Infra.Services.Audit;
using Vnti.Infra.Services.Identity;

namespace Vnti.Infra.Services.Applications;

/// <summary>
/// OP items 2 to 5: what the Applications queue shows. <paramref name="View"/> is all, mine (claimed by the caller) or
/// unclaimed (an open officer task nobody holds). Number and passport are exact; name is the exact full name or surname
/// (protected lookups, never a partial match). Sort is one of <see cref="SvcCaseReview.SortColumns"/>; none keeps the
/// queue order (decision due, traveller priority, expedited, oldest).
/// </summary>
public sealed record QueueQuery(
    ApplicationStatus? Status = null,
    string? View = null,
    string? Number = null,
    string? Passport = null,
    string? Name = null,
    string? Nationality = null,
    string? Risk = null,
    bool OverdueOnly = false,
    bool ExpeditedOnly = false,
    string? From = null,
    string? To = null,
    string? Sort = null,
    bool Descending = false,
    int Page = 1,
    int Size = 50,
    string? Kind = null,
    string? Shown = null,
    string? Type = null);

/// <summary>
/// ADR-092: how the case stands for the person who opened its page. <paramref name="State"/> is one of
/// <see cref="Mine"/>, <see cref="Other"/> (somebody holds it: read only), <see cref="Free"/> (nobody holds it) and
/// <see cref="ReadOnly"/> (nothing on it waits for this person).
/// </summary>
/// <param name="ReleasedAt">When the claim ends without further activity; null when claims are not released here.</param>
/// <param name="ActiveAt">When the holder was last active on the case; given only to the holder, who sends it back when leaving the page.</param>
public sealed record CaseClaimView(string State, Identity.StaffRef? Holder = null, DateTimeOffset? ReleasedAt = null, DateTimeOffset? ActiveAt = null)
{
    public const string Mine = "mine";
    public const string Other = "other";
    public const string Free = "free";
    public const string ReadOnly = "read-only";
}

/// <summary>ADR-098: how much waits in one list of the menu; <paramref name="Late"/>: one of them is past its time to decide.</summary>
public sealed record MenuCount(int Count, bool Late)
{
    public static MenuCount None { get; } = new(0, false);
}

public sealed record MenuCounts(MenuCount Citizens, MenuCount Foreign, MenuCount Trips);

/// <summary>ADR-092, ADR-094: what the list shows in place of the stored status, and may be filtered by.</summary>
public static class ShownStatuses
{
    /// <summary>The traveller answered; nobody decided or asked again since.</summary>
    public const string Resubmitted = "Resubmitted";

    /// <summary>Somebody asked to suspend, reinstate or revoke the approval, and a supervisor has to agree.</summary>
    public const string AwaitingSupervisor = "AwaitingSupervisor";
    public const string Suspended = "Suspended";
    public const string Revoked = "Revoked";

    public static readonly IReadOnlyList<string> All = [Resubmitted, AwaitingSupervisor, Suspended, Revoked];

    /// <summary>The statuses in which an answer still waits for the officer.</summary>
    public static readonly IReadOnlyList<ApplicationStatus> Answered = [ApplicationStatus.InAssessment, ApplicationStatus.UnderReview];
}

public sealed partial class SvcCaseReview
{
    public const string ViewAll = "all";
    public const string ViewMine = "mine";
    public const string ViewUnclaimed = "unclaimed";
    public const string TypeNew = "new";
    public const string TypeRenewal = "renewal";

    /// <summary>OP item 5: the columns the queue sorts by on the server; anything else is refused.</summary>
    public static readonly IReadOnlyList<string> SortColumns = ["received", "due", "risk", "status"];

    public async Task<IReadOnlyList<CaseSummary>> QueueAsync(ApplicationStatus? status, CancellationToken cancellationToken) =>
        (await QueuePageAsync(new QueueQuery(status, Size: 200), "system", cancellationToken)).Items;

    /// <summary>One page of the queue, with the total; size 1 to 200. A search by number, passport or name is audited.</summary>
    public async Task<(IReadOnlyList<CaseSummary> Items, int Total)> QueuePageAsync(QueueQuery q, string actor, CancellationToken cancellationToken)
    {
        var page = Math.Max(1, q.Page);
        var size = Math.Clamp(q.Size, 1, 200);
        if (q.Sort is { Length: > 0 } sort && !SortColumns.Contains(sort))
        {
            throw ServiceProblemException.Invalid("sort-unknown", $"sort is one of {string.Join(", ", SortColumns)}");
        }

        if (q.View is { Length: > 0 } view && view is not (ViewAll or ViewMine or ViewUnclaimed))
        {
            throw ServiceProblemException.Invalid("view-unknown", "view is all, mine or unclaimed");
        }

        if (q.Risk is { Length: > 0 } risk && !Core.Services.Assessments.RiskLevels.All.Contains(risk))
        {
            throw ServiceProblemException.Invalid("risk-unknown", $"risk is one of {string.Join(", ", Core.Services.Assessments.RiskLevels.All)}");
        }

        if (q.Type is { Length: > 0 } type && type is not (TypeNew or TypeRenewal))
        {
            throw ServiceProblemException.Invalid("type-unknown", "type is new or renewal");
        }

        if (q.Shown is { Length: > 0 } wanted && !ShownStatuses.All.Contains(wanted))
        {
            throw ServiceProblemException.Invalid("status-unknown", $"the shown status is one of {string.Join(", ", ShownStatuses.All)}");
        }

        var handling = (await settings.GetAsync(cancellationToken)).Body.CaseHandling ?? new Settings.CaseHandlingSettings();
        var now = timeProvider.GetUtcNow();
        // ADR-094: a request that waits for a supervisor is found whatever the date range says.
        var range = q.Shown == ShownStatuses.AwaitingSupervisor ? null : DateRange.Parse(q.From, q.To, handling.Zone, now);

        var session = unitOfWork.Session;
        var approvals = session.Query<Authorisation>();
        var query = access.Visible(session.Query<DestinationApplication>(), CaseAccess.CheckKind(q.Kind));
        if (!string.IsNullOrEmpty(q.Shown))
        {
            query = q.Shown switch
            {
                ShownStatuses.Resubmitted => query.Where(a => a.ResubmittedAt != null && (a.Status == ApplicationStatus.InAssessment || a.Status == ApplicationStatus.UnderReview)),
                ShownStatuses.AwaitingSupervisor => query.Where(a => approvals.Any(x => x.ApplicationId == a.Id && x.PendingBy != null)),
                ShownStatuses.Suspended => query.Where(a => approvals.Any(x => x.ApplicationId == a.Id && x.Status == AuthorisationStatus.Suspended)),
                _ => query.Where(a => approvals.Any(x => x.ApplicationId == a.Id && x.Status == AuthorisationStatus.Revoked)),
            };
        }
        else if (q.Status is not null)
        {
            query = query.Where(a => a.Status == q.Status);
        }
        else if (string.IsNullOrWhiteSpace(q.Number))
        {
            // ADR-083: an unpaid application is the traveller's draft. An officer finds it by its number or that status.
            query = query.Where(a => a.Status != ApplicationStatus.AwaitingPayment);
        }

        if (string.IsNullOrWhiteSpace(q.Number))
        {
            query = query.Where(a => !a.Discarded);
        }

        if (range is not null)
        {
            query = query.Where(a => a.ReceivedAt >= range.From && a.ReceivedAt < range.To);
        }

        var searched = new List<string>();
        if (!string.IsNullOrWhiteSpace(q.Number))
        {
            var number = q.Number.Trim().ToUpperInvariant();
            // ADR-094: the number of the approval finds its application too.
            query = query.Where(a => a.ApplicationNumber == number || approvals.Any(x => x.ApplicationId == a.Id && x.AuthorisationNumber == number));
            searched.Add($"number {number}");
        }

        var protector = caseStatus.Protector;
        if (!string.IsNullOrWhiteSpace(q.Passport))
        {
            var lookup = protector.Lookup(q.Passport.Trim());
            query = query.Where(a => a.DocumentNumberLookup == lookup);
            searched.Add($"passport lookup {lookup[..12]}");
        }

        if (!string.IsNullOrWhiteSpace(q.Name))
        {
            var lookup = SvcOwnHistory.NameLookupOf(protector, q.Name);
            query = query.Where(a => a.NameLookup == lookup || a.SurnameLookup == lookup);
            searched.Add($"name lookup {lookup[..12]}");
        }

        if (!string.IsNullOrWhiteSpace(q.Nationality))
        {
            var nationality = q.Nationality.Trim().ToUpperInvariant();
            query = query.Where(a => a.Nationality == nationality);
        }

        if (!string.IsNullOrWhiteSpace(q.Risk))
        {
            query = query.Where(a => a.RiskLevel == q.Risk);
        }

        if (!string.IsNullOrEmpty(q.Type))
        {
            var renewal = q.Type == TypeRenewal;
            query = query.Where(a => a.Renewal == renewal);
        }

        if (q.OverdueOnly)
        {
            query = query.Where(a => a.DecidedAt == null && a.DecisionPausedAt == null && a.DecisionDueAt != null && a.DecisionDueAt < now);
        }

        if (q.ExpeditedOnly)
        {
            query = query.Where(a => a.Expedited || a.Priority);
        }

        var tasks = session.Query<ReviewTask>();
        if (q.View == ViewMine)
        {
            query = query.Where(a => tasks.Any(t => t.ApplicationId == a.Id && t.Status == ReviewTaskStatus.Claimed && t.ClaimedBy == actor));
        }
        else if (q.View == ViewUnclaimed)
        {
            query = query.Where(a => tasks.Any(t => t.ApplicationId == a.Id && t.Status == ReviewTaskStatus.Open) && !tasks.Any(t => t.ApplicationId == a.Id && t.Status == ReviewTaskStatus.Claimed));
        }

        var total = await query.CountAsync(cancellationToken);
        var applications = await Ordered(query, q.Sort, q.Descending).Skip((page - 1) * size).Take(size).ToListAsync(cancellationToken);
        if (searched.Count > 0)
        {
            // OP item 2: who searched for what. Passport and name are written as the start of their keyed lookup, never in clear.
            await audit.AppendAsync(session, new AuditEntry(actor, "applications.searched", AuditOutcomes.Succeeded, TargetType: nameof(DestinationApplication), Reason: $"{string.Join("; ", searched)}; {total} found", Purpose: Core.Services.Messaging.MessagePurposes.ApplicationProcessing), cancellationToken);
        }

        var ids = applications.Select(a => a.Id).ToList();
        var open = await session.Query<ReviewTask>().Where(t => ids.Contains(t.ApplicationId) && (t.Status == ReviewTaskStatus.Open || t.Status == ReviewTaskStatus.Claimed)).ToListAsync(cancellationToken);
        var names = await staff.NamesAsync(open.Select(t => t.ClaimedBy), cancellationToken);
        var approved = ids.Count == 0 ? [] : await session.Query<Authorisation>().Where(x => ids.Contains(x.ApplicationId)).Select(x => new { x.ApplicationId, x.Status, x.PendingAction }).ToListAsync(cancellationToken);
        return (applications.Select(a =>
        {
            var tasks = open.Where(t => t.ApplicationId == a.Id).ToList();
            var claimedBy = tasks.Select(t => t.ClaimedBy).FirstOrDefault(c => c is not null);
            var approval = approved.FirstOrDefault(x => x.ApplicationId == a.Id);
            return Summarise(a, CaseClaims.Shown(tasks), claimedBy) with
            {
                Claimant = claimedBy is null ? null : names[claimedBy],
                ApprovalStatus = approval?.Status,
                PendingAction = approval?.PendingAction,
            };
        }).ToList(), total);
    }

    private static IQueryable<DestinationApplication> Ordered(IQueryable<DestinationApplication> query, string? sort, bool descending)
    {
        // Soonest decision target first, then the traveller's priority destinations (ADR-028), then expedited, then oldest (FR-PAY-014).
        IQueryable<DestinationApplication> QueueOrder(IQueryable<DestinationApplication> q) =>
            q.OrderBy(a => a.DecisionDueAt == null).ThenBy(a => a.DecisionDueAt).ThenByDescending(a => a.Priority).ThenByDescending(a => a.Expedited).ThenBy(a => a.ReceivedAt).ThenBy(a => a.Id);

        return sort switch
        {
            "received" => descending ? query.OrderByDescending(a => a.ReceivedAt).ThenBy(a => a.Id) : query.OrderBy(a => a.ReceivedAt).ThenBy(a => a.Id),
            "due" => descending
                ? query.OrderBy(a => a.DecisionDueAt == null).ThenByDescending(a => a.DecisionDueAt).ThenBy(a => a.Id)
                : query.OrderBy(a => a.DecisionDueAt == null).ThenBy(a => a.DecisionDueAt).ThenBy(a => a.Id),
            "risk" => descending
                ? query.OrderByDescending(a => a.RiskLevel == "critical" ? 4 : a.RiskLevel == "high" ? 3 : a.RiskLevel == "medium" ? 2 : a.RiskLevel == "low" ? 1 : 0).ThenBy(a => a.ReceivedAt).ThenBy(a => a.Id)
                : query.OrderBy(a => a.RiskLevel == "critical" ? 4 : a.RiskLevel == "high" ? 3 : a.RiskLevel == "medium" ? 2 : a.RiskLevel == "low" ? 1 : 0).ThenBy(a => a.ReceivedAt).ThenBy(a => a.Id),
            "status" => descending ? query.OrderByDescending(a => a.Status).ThenBy(a => a.ReceivedAt).ThenBy(a => a.Id) : query.OrderBy(a => a.Status).ThenBy(a => a.ReceivedAt).ThenBy(a => a.Id),
            _ => QueueOrder(query),
        };
    }

    /// <summary>The roles the person holds for task purposes: the main role and the extra roles of ADR-055.</summary>
    private async Task<List<string>> HeldRolesAsync(string actor, string role, CancellationToken cancellationToken)
    {
        var held = new List<string> { role };
        if (Guid.TryParse(actor, out var actorId) && await AccessResolver.AttributesAsync(unitOfWork.Session, actorId, cancellationToken) is { } access)
        {
            held.AddRange(AccessResolver.Parse(access.ExtraRolesJson));
        }

        return held;
    }

    private async Task<bool> MayTakeAnyAsync(IReadOnlyList<ReviewTask> tasks, string actor, string role, CancellationToken cancellationToken)
    {
        var held = await HeldRolesAsync(actor, role, cancellationToken);
        return tasks.Any(t => MayTake(t, held));
    }

    private static bool MayTake(ReviewTask task, IReadOnlyCollection<string> held) =>
        held.Contains(task.RequiredRole) || held.Contains(Roles.Supervisor) || held.Contains(Roles.TechnicalAdmin);

    /// <summary>ADR-085: claims the case: every open task on it the person may take, or the case itself when none is open.</summary>
    public async Task ClaimAsync(Guid applicationId, string actor, string role, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var application = await session.GetAsync<DestinationApplication>(applicationId, LockMode.Upgrade, cancellationToken) ?? throw ServiceProblemException.NotFound("application");
        var open = await CaseClaims.OpenTasksAsync(session, applicationId, cancellationToken);
        var now = timeProvider.GetUtcNow();
        if (open.Count == 0)
        {
            open = [await ControlTaskAsync(application, now, cancellationToken)];
        }

        var held = await HeldRolesAsync(actor, role, cancellationToken);
        var may = open.Where(t => MayTake(t, held)).ToList();
        if (may.Count == 0)
        {
            throw new ServiceProblemException(ProblemKind.Forbidden, "role", $"this task needs the {open[0].RequiredRole} role");
        }

        if (open.Any(t => t.Status == ReviewTaskStatus.Claimed && t.ClaimedBy != actor))
        {
            throw ServiceProblemException.Conflict("claimed", "another officer has claimed this case");
        }

        await ClaimTasksAsync(may, actor, now, null, cancellationToken);
    }

    /// <summary>The task that carries a claim on a case nothing is open on; refused when there is nothing left to do on it.</summary>
    private async Task<ReviewTask> ControlTaskAsync(DestinationApplication application, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var instance = await session.Query<WorkflowInstance>().SingleOrDefaultAsync(i => i.ApplicationId == application.Id, cancellationToken);
        if (instance is null || !await MayControlAsync(application, cancellationToken))
        {
            throw ServiceProblemException.Conflict("no-task", "this application has no open review task");
        }

        var task = ReviewTask.Create(Guid.CreateVersion7(), application.Id, instance.Id, CaseClaims.ControlStep, Roles.Officer, now);
        await session.SaveAsync(task, cancellationToken);
        return task;
    }

    /// <summary>Whether something can still be done on a case without an open task: it is not final, or a hit or a trip on it waits for a person.</summary>
    private async Task<bool> MayControlAsync(DestinationApplication application, CancellationToken cancellationToken) =>
        !ApplicationLifecycle.IsFinal(application.Status)
        || await unitOfWork.Session.Query<ScreeningHit>().AnyAsync(h => h.ApplicationId == application.Id && h.Status == ScreeningHitStatus.Unresolved, cancellationToken)
        || await unitOfWork.Session.Query<TripCheck>().AnyAsync(c => c.ApplicationId == application.Id && c.Status == TripCheckStatus.AwaitingOfficer, cancellationToken);

    private async Task ClaimTasksAsync(IEnumerable<ReviewTask> tasks, string actor, DateTimeOffset now, string? how, CancellationToken cancellationToken, bool openedOnly = false)
    {
        foreach (var task in tasks)
        {
            CaseClaims.Claim(task, actor, now, openedOnly);
            await audit.AppendAsync(unitOfWork.Session, new AuditEntry(actor, "review-task.claimed", AuditOutcomes.Succeeded, TargetType: nameof(ReviewTask), TargetId: task.Id.ToString(), Reason: how), cancellationToken);
        }
    }

    /// <summary>
    /// ADR-092, ADR-097: the person opened the page of a case. It is claimed for them when it waits for an officer, they may
    /// decide it and nobody holds it, whatever their role. A case they had opened before and done nothing on is let go of.
    /// </summary>
    public async Task<CaseClaimView> OpenAsync(Guid applicationId, string actor, string role, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var application = await session.GetAsync<DestinationApplication>(applicationId, LockMode.Upgrade, cancellationToken) ?? throw ServiceProblemException.NotFound("application");
        var now = timeProvider.GetUtcNow();
        foreach (var task in await session.Query<ReviewTask>().Where(t => t.Status == ReviewTaskStatus.Claimed && t.ClaimedBy == actor && t.OpenedOnly && t.ApplicationId != applicationId).ToListAsync(cancellationToken))
        {
            await LetGoAsync(task, actor, now, "opened another case; nothing was done on this one", cancellationToken);
        }

        var open = await CaseClaims.OpenTasksAsync(session, applicationId, cancellationToken);
        if (access.MayDecide(application.Nationality) && open.Count > 0 && open.All(t => t.Status == ReviewTaskStatus.Open))
        {
            var held = await HeldRolesAsync(actor, role, cancellationToken);
            await ClaimTasksAsync(open.Where(t => MayTake(t, held)), actor, now, "opened the case", cancellationToken, openedOnly: true);
        }
        else
        {
            // Opened again (a reload, another tab): the page that is left behind must not let go of it.
            foreach (var task in open.Where(t => t.Status == ReviewTaskStatus.Claimed && t.ClaimedBy == actor))
            {
                task.LastActivityAt = now;
            }
        }

        return await ClaimViewAsync(application, open, actor, role, cancellationToken);
    }

    /// <summary>
    /// ADR-097: the person left the page of a case. It is free again at once when opening it was all they did.
    /// <paramref name="activeAt"/> is the last activity the page knew of: when there was one since, the case is open in
    /// another tab or was opened again, and stays claimed.
    /// </summary>
    public async Task LeaveAsync(Guid applicationId, DateTimeOffset activeAt, string actor, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        _ = await session.GetAsync<DestinationApplication>(applicationId, LockMode.Upgrade, cancellationToken) ?? throw ServiceProblemException.NotFound("application");
        var held = (await CaseClaims.OpenTasksAsync(session, applicationId, cancellationToken)).Where(t => t.Status == ReviewTaskStatus.Claimed && t.ClaimedBy == actor).ToList();
        if (held.Count == 0 || held.Any(t => !t.OpenedOnly || t.LastActivityAt > activeAt.AddMilliseconds(1)))
        {
            return;
        }

        foreach (var task in held)
        {
            await LetGoAsync(task, actor, timeProvider.GetUtcNow(), "left the case; nothing was done on it", cancellationToken);
        }
    }

    private async Task LetGoAsync(ReviewTask task, string actor, DateTimeOffset now, string reason, CancellationToken cancellationToken)
    {
        CaseClaims.Release(task, now);
        await audit.AppendAsync(unitOfWork.Session, new AuditEntry(actor, "review-task.released", AuditOutcomes.Succeeded, TargetType: nameof(ReviewTask), TargetId: task.Id.ToString(), Reason: reason), cancellationToken);
    }

    /// <summary>
    /// ADR-092: the person is still working on the page (<paramref name="edited"/>: they typed something). The page asks at
    /// most once a minute, and an earlier note is not written again. The answer tells the page whether the claim still stands.
    /// </summary>
    public async Task<CaseClaimView> ActivityAsync(Guid applicationId, bool edited, string actor, string role, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var application = await session.GetAsync<DestinationApplication>(applicationId, cancellationToken) ?? throw ServiceProblemException.NotFound("application");
        var now = timeProvider.GetUtcNow();
        var open = await CaseClaims.OpenTasksAsync(session, applicationId, cancellationToken);
        var mine = open.Where(t => t.Status == ReviewTaskStatus.Claimed && t.ClaimedBy == actor).ToList();
        if (edited && mine.Any(t => t.OpenedOnly))
        {
            await CaseClaims.MarkWorkedOnAsync(session, applicationId, actor, cancellationToken);
        }

        if (mine.Any(t => t.LastActivityAt is not { } last || last < now.AddSeconds(-ActivitySeconds)))
        {
            await CaseClaims.TouchAsync(session, applicationId, actor, now, cancellationToken);
            foreach (var task in mine)
            {
                await session.RefreshAsync(task, cancellationToken);
            }
        }

        return await ClaimViewAsync(application, open, actor, role, cancellationToken);
    }

    private const int ActivitySeconds = 50;

    /// <summary>Who holds the case, for the page of one of its trips (ADR-093).</summary>
    public async Task<CaseClaimView> ClaimOfAsync(DestinationApplication application, string actor, string role, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(application);
        return await ClaimViewAsync(application, await CaseClaims.OpenTasksAsync(unitOfWork.Session, application.Id, cancellationToken), actor, role, cancellationToken);
    }

    private async Task<CaseClaimView> ClaimViewAsync(DestinationApplication application, IReadOnlyList<ReviewTask> open, string actor, string role, CancellationToken cancellationToken)
    {
        if (open.FirstOrDefault(t => t.Status == ReviewTaskStatus.Claimed) is { } claimed)
        {
            var minutes = ((await settings.GetAsync(cancellationToken)).Body.CaseHandling ?? new Settings.CaseHandlingSettings()).ClaimReleaseMinutes;
            var active = claimed.LastActivityAt ?? claimed.ClaimedAt ?? claimed.CreatedAt;
            DateTimeOffset? until = minutes == 0 ? null : active.AddMinutes(minutes);
            return claimed.ClaimedBy == actor
                ? new CaseClaimView(CaseClaimView.Mine, ReleasedAt: until, ActiveAt: active)
                : new CaseClaimView(CaseClaimView.Other, (await staff.NamesAsync([claimed.ClaimedBy], cancellationToken))[claimed.ClaimedBy!], until);
        }

        var may = access.MayDecide(application.Nationality) && (open.Count > 0
            ? await MayTakeAnyAsync(open, actor, role, cancellationToken)
            : await unitOfWork.Session.Query<WorkflowInstance>().AnyAsync(i => i.ApplicationId == application.Id, cancellationToken) && await MayControlAsync(application, cancellationToken));
        return new CaseClaimView(may ? CaseClaimView.Free : CaseClaimView.ReadOnly);
    }

    /// <summary>
    /// ADR-098: the numbers in the menu: cases and trips that wait for an officer and that this person may take or has claimed.
    /// A colleague's case, one that waits for the traveller, a payment or an automatic check, and a cancelled trip are not counted.
    /// </summary>
    public async Task<MenuCounts> WaitingAsync(string actor, string role, CancellationToken cancellationToken)
    {
        var held = await HeldRolesAsync(actor, role, cancellationToken);
        var any = held.Contains(Roles.Supervisor) || held.Contains(Roles.TechnicalAdmin);
        return new MenuCounts(
            await WaitingCasesAsync(CaseKinds.Citizens, actor, held, any, cancellationToken),
            await WaitingCasesAsync(CaseKinds.Foreign, actor, held, any, cancellationToken),
            await WaitingTripsAsync(actor, held, any, cancellationToken));
    }

    private async Task<MenuCount> WaitingCasesAsync(string kind, string actor, List<string> held, bool any, CancellationToken cancellationToken)
    {
        if (access.Decidable(kind).Count == 0)
        {
            return MenuCount.None;
        }

        var session = unitOfWork.Session;
        var tasks = session.Query<ReviewTask>();
        var waiting = access.DecidableOf(session.Query<DestinationApplication>(), kind).Where(a => !a.Discarded
            && tasks.Any(t => t.ApplicationId == a.Id && t.StepId != CaseClaims.ControlStep && t.StepId != CaseClaims.TripReviewStep && (any || held.Contains(t.RequiredRole))
                && (t.Status == ReviewTaskStatus.Open || (t.Status == ReviewTaskStatus.Claimed && t.ClaimedBy == actor)))
            && !tasks.Any(t => t.ApplicationId == a.Id && t.Status == ReviewTaskStatus.Claimed && t.ClaimedBy != actor));
        var now = timeProvider.GetUtcNow();
        var count = await waiting.CountAsync(cancellationToken);
        return count == 0 ? MenuCount.None : new MenuCount(count, await waiting.AnyAsync(a => a.DecidedAt == null && a.DecisionPausedAt == null && a.DecisionDueAt != null && a.DecisionDueAt < now, cancellationToken));
    }

    private async Task<MenuCount> WaitingTripsAsync(string actor, List<string> held, bool any, CancellationToken cancellationToken)
    {
        if (access.Decidable().Count == 0 || !(any || held.Contains(Roles.Officer)))
        {
            return MenuCount.None;
        }

        var session = unitOfWork.Session;
        var zone = ((await settings.GetAsync(cancellationToken)).Body.CaseHandling ?? new Settings.CaseHandlingSettings()).Zone;
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), zone).DateTime);
        var tasks = session.Query<ReviewTask>();
        var cases = access.DecidableOf(session.Query<DestinationApplication>());
        return new MenuCount(await session.Query<TripCheck>().CountAsync(c => c.Status == TripCheckStatus.AwaitingOfficer && c.ArrivalDate >= today
            && cases.Any(a => a.Id == c.ApplicationId)
            && !tasks.Any(t => t.ApplicationId == c.ApplicationId && t.Status == ReviewTaskStatus.Claimed && t.ClaimedBy != actor), cancellationToken), false);
    }

    /// <summary>Whether "Claim next" has a case to give this person; the queue shows the button only then (Ahmad, 25 December 2026).</summary>
    public async Task<bool> CanClaimNextAsync(string actor, string role, CancellationToken cancellationToken, string? kind = null)
    {
        kind = CaseAccess.CheckKind(kind);
        if (access.Decidable(kind).Count == 0)
        {
            return false;
        }

        var cases = access.DecidableOf(unitOfWork.Session.Query<DestinationApplication>(), kind);
        var held = await HeldRolesAsync(actor, role, cancellationToken);
        var any = held.Contains(Roles.Supervisor) || held.Contains(Roles.TechnicalAdmin);
        return await unitOfWork.Session.Query<ReviewTask>().AnyAsync(t => t.Status == ReviewTaskStatus.Open && (any || held.Contains(t.RequiredRole))
            && cases.Any(a => a.Id == t.ApplicationId)
            && !unitOfWork.Session.Query<ReviewTask>().Any(h => h.ApplicationId == t.ApplicationId && h.Status == ReviewTaskStatus.Claimed), cancellationToken);
    }

    /// <summary>
    /// OP item 3: "Claim next" assigns the first unclaimed case in queue order whose task the person may take; no picking.
    /// Two officers pressing at once never get the same case: the row is locked and a locked row is skipped.
    /// </summary>
    /// <returns>The application claimed, or null when nothing is waiting.</returns>
    public async Task<Guid?> ClaimNextAsync(string actor, string role, CancellationToken cancellationToken, string? kind = null)
    {
        var kinds = access.Decidable(CaseAccess.CheckKind(kind));
        if (kinds.Count == 0)
        {
            return null;
        }

        var held = await HeldRolesAsync(actor, role, cancellationToken);
        var any = held.Contains(Roles.Supervisor) || held.Contains(Roles.TechnicalAdmin);
        var session = unitOfWork.Session;
        var roleFilter = any ? string.Empty : "AND t.required_role IN (:roles) ";
        var kindFilter = kinds.Count > 1 ? string.Empty : kinds[0] == CaseKinds.Citizens ? "AND a.nationality = :own " : "AND a.nationality <> :own ";
        var sql = "SELECT CAST(t.id AS text) AS task_id FROM review_task t JOIN destination_application a ON a.id = t.application_id "
            + $"WHERE t.status = 'Open' {roleFilter}{kindFilter}"
            + "AND NOT EXISTS (SELECT 1 FROM review_task h WHERE h.application_id = t.application_id AND h.status = 'Claimed') "
            + "ORDER BY (a.decision_due_at IS NULL), a.decision_due_at, a.priority DESC, a.expedited DESC, a.received_at, a.id "
            + "LIMIT 1 FOR UPDATE OF t SKIP LOCKED";
        var query = session.CreateSQLQuery(sql).AddScalar("task_id", global::NHibernate.NHibernateUtil.String);
        if (!any)
        {
            query.SetParameterList("roles", held.Distinct().ToArray());
        }

        if (kindFilter.Length > 0)
        {
            query.SetParameter("own", access.Own);
        }

        var found = await query.UniqueResultAsync<string?>(cancellationToken);
        if (found is null)
        {
            return null;
        }

        var task = await session.GetAsync<ReviewTask>(Guid.Parse(found), cancellationToken);
        // ADR-085: the claim covers the case, so the other open tasks this person may take go with it.
        var tasks = (await CaseClaims.OpenTasksAsync(session, task.ApplicationId, cancellationToken)).Where(t => t.Id == task.Id || MayTake(t, held));
        await ClaimTasksAsync(tasks, actor, timeProvider.GetUtcNow(), "claim next", cancellationToken);
        return task.ApplicationId;
    }

    /// <summary>The person who claimed a case lets go of it (ADR-055), or a supervisor releases anyone's claim with a reason (OP item 7).</summary>
    public async Task ReleaseAsync(Guid applicationId, string actor, CancellationToken cancellationToken, bool supervisor = false, string? reason = null)
    {
        var claimed = (await CaseClaims.OpenTasksAsync(unitOfWork.Session, applicationId, cancellationToken)).Where(t => t.Status == ReviewTaskStatus.Claimed).ToList();
        if (claimed.Count == 0)
        {
            throw ServiceProblemException.Conflict("not-claimed", "the case is not claimed");
        }

        var mine = claimed.Where(t => t.ClaimedBy == actor).ToList();
        var own = mine.Count > 0;
        if (!own && !supervisor)
        {
            throw ServiceProblemException.Conflict("not-claimed-by-you", "only the person who claimed the case, or a supervisor, can release it");
        }

        if (!own && string.IsNullOrWhiteSpace(reason))
        {
            throw ServiceProblemException.Invalid("reason-required", "releasing another person's claim needs a reason");
        }

        foreach (var task in own ? mine : claimed)
        {
            var previous = task.ClaimedBy;
            CaseClaims.Release(task, timeProvider.GetUtcNow());
            await audit.AppendAsync(unitOfWork.Session, new AuditEntry(actor, own ? "review-task.released" : "review-task.released-by-supervisor", AuditOutcomes.Succeeded, TargetType: nameof(ReviewTask), TargetId: task.Id.ToString(),
                Reason: own ? reason : $"claim of {previous} released: {reason!.Trim()}"), cancellationToken);
        }
    }

    /// <summary>OP item 7: a supervisor gives a claimed or unclaimed case to a named staff member who may take its task, with a reason.</summary>
    /// <summary>
    /// OP item 7: the active staff members a supervisor may hand the open task to (those holding its role, a supervisor or a
    /// technical admin), by name. Staff accounts of one country are few, so the role check per account is acceptable here.
    /// </summary>
    public async Task<IReadOnlyList<Identity.StaffRef>> AssigneesAsync(Guid applicationId, CancellationToken cancellationToken)
    {
        var task = await OpenTaskAsync(applicationId, cancellationToken);
        var accounts = await unitOfWork.Session.Query<UserAccount>().Where(a => a.Kind != AccountKind.Traveller && a.Active)
            .ToListAsync(cancellationToken);
        var nationality = await unitOfWork.Session.Query<DestinationApplication>().Where(a => a.Id == applicationId).Select(a => a.Nationality).SingleAsync(cancellationToken);
        var result = new List<Identity.StaffRef>();
        foreach (var a in accounts)
        {
            // ADR-095: only somebody who may decide this kind of case.
            if (MayTake(task, await HeldRolesAsync(a.Id.ToString(), a.Role, cancellationToken))
                && (await AccessResolver.EffectiveAsync(unitOfWork.Session, a, timeProvider.GetUtcNow(), cancellationToken)).Contains(access.DecidePermissionOf(nationality)))
            {
                result.Add(new Identity.StaffRef(a.Id.ToString(), string.IsNullOrWhiteSpace(a.DisplayName) ? a.Email : a.DisplayName, a.Email));
            }
        }

        return result.OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public async Task ReassignAsync(Guid applicationId, Guid toAccount, string reason, string actor, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            throw ServiceProblemException.Invalid("reason-required", "a reassignment needs a reason");
        }

        var session = unitOfWork.Session;
        var task = await OpenTaskAsync(applicationId, cancellationToken);
        var account = await session.GetAsync<UserAccount>(toAccount, cancellationToken);
        if (account is null || account.Kind == AccountKind.Traveller || !account.Active)
        {
            throw ServiceProblemException.Invalid("assignee-unknown", "the person is not an active staff member of this country");
        }

        var held = await HeldRolesAsync(account.Id.ToString(), account.Role, cancellationToken);
        if (!MayTake(task, held))
        {
            throw ServiceProblemException.Invalid("assignee-role", $"this task needs the {task.RequiredRole} role");
        }

        // ADR-095: the new holder must be allowed to decide this kind of case.
        var nationality = await session.Query<DestinationApplication>().Where(a => a.Id == applicationId).Select(a => a.Nationality).SingleAsync(cancellationToken);
        if (!(await AccessResolver.EffectiveAsync(session, account, timeProvider.GetUtcNow(), cancellationToken)).Contains(access.DecidePermissionOf(nationality)))
        {
            throw ServiceProblemException.Invalid("assignee-role", "this person may not decide this kind of case");
        }

        // ADR-085: the whole case changes hands; a task the new holder may not take is open again.
        var now = timeProvider.GetUtcNow();
        foreach (var open in await CaseClaims.OpenTasksAsync(session, applicationId, cancellationToken))
        {
            var previous = open.ClaimedBy;
            if (!MayTake(open, held))
            {
                if (previous is not null)
                {
                    CaseClaims.Release(open, now);
                }

                continue;
            }

            CaseClaims.Claim(open, account.Id.ToString(), now);
            await audit.AppendAsync(session, new AuditEntry(actor, "review-task.reassigned", AuditOutcomes.Succeeded, TargetType: nameof(ReviewTask), TargetId: open.Id.ToString(),
                Reason: $"{previous ?? "unclaimed"} -> {account.Id}: {reason.Trim()}"), cancellationToken);
        }
    }

    /// <summary>OP item 7: releases claims idle longer than the country's setting. Run by the node's job worker.</summary>
    public async Task<int> ReleaseIdleClaimsAsync(CancellationToken cancellationToken)
    {
        var handling = (await settings.GetAsync(cancellationToken)).Body.CaseHandling ?? new Settings.CaseHandlingSettings();
        if (handling.ClaimReleaseMinutes is not (> 0 and var minutes))
        {
            return 0;
        }

        var cutoff = timeProvider.GetUtcNow().AddMinutes(-minutes);
        var session = unitOfWork.Session;
        var idle = await session.Query<ReviewTask>().Where(t => t.Status == ReviewTaskStatus.Claimed && (t.LastActivityAt ?? t.ClaimedAt ?? t.CreatedAt) < cutoff).Take(200).ToListAsync(cancellationToken);
        foreach (var task in idle)
        {
            var previous = task.ClaimedBy;
            CaseClaims.Release(task, timeProvider.GetUtcNow());
            await audit.AppendAsync(session, new AuditEntry("system:claim-release", "review-task.released-idle", AuditOutcomes.Succeeded, TargetType: nameof(ReviewTask), TargetId: task.Id.ToString(),
                Reason: $"claim of {previous} idle over {minutes} minutes"), cancellationToken);
        }

        return idle.Count;
    }
}
