using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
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
    int Size = 50);

public sealed partial class SvcCaseReview
{
    public const string ViewAll = "all";
    public const string ViewMine = "mine";
    public const string ViewUnclaimed = "unclaimed";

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

        var handling = (await settings.GetAsync(cancellationToken)).Body.CaseHandling ?? new Settings.CaseHandlingSettings();
        var now = timeProvider.GetUtcNow();
        var range = DateRange.Parse(q.From, q.To, handling.Zone, now);

        var session = unitOfWork.Session;
        var query = session.Query<DestinationApplication>();
        if (q.Status is not null)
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
            query = query.Where(a => a.ApplicationNumber == number);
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

        if (q.OverdueOnly)
        {
            query = query.Where(a => a.DecidedAt == null && a.DecisionDueAt != null && a.DecisionDueAt < now);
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
            query = query.Where(a => tasks.Any(t => t.ApplicationId == a.Id && t.Status == ReviewTaskStatus.Open));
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
        return (applications.Select(a =>
        {
            var task = open.FirstOrDefault(t => t.ApplicationId == a.Id);
            return Summarise(a, task) with { Claimant = task?.ClaimedBy is { } by ? names[by] : null };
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

    private static bool MayTake(ReviewTask task, IReadOnlyCollection<string> held) =>
        held.Contains(task.RequiredRole) || held.Contains(Roles.Supervisor) || held.Contains(Roles.TechnicalAdmin);

    public async Task ClaimAsync(Guid applicationId, string actor, string role, CancellationToken cancellationToken)
    {
        var task = await OpenTaskAsync(applicationId, cancellationToken);
        if (!MayTake(task, await HeldRolesAsync(actor, role, cancellationToken)))
        {
            throw new ServiceProblemException(ProblemKind.Forbidden, "role", $"this task needs the {task.RequiredRole} role");
        }

        if (task.Status == ReviewTaskStatus.Claimed && task.ClaimedBy != actor)
        {
            throw ServiceProblemException.Conflict("claimed", "another officer has claimed this case");
        }

        var now = timeProvider.GetUtcNow();
        task.Status = ReviewTaskStatus.Claimed;
        task.ClaimedBy = actor;
        task.ClaimedAt ??= now;
        task.LastActivityAt = now;
        await audit.AppendAsync(unitOfWork.Session, new AuditEntry(actor, "review-task.claimed", AuditOutcomes.Succeeded, TargetType: nameof(ReviewTask), TargetId: task.Id.ToString()), cancellationToken);
    }

    /// <summary>Whether "Claim next" has a case to give this person; the queue shows the button only then (Ahmad, 25 December 2026).</summary>
    public async Task<bool> CanClaimNextAsync(string actor, string role, CancellationToken cancellationToken)
    {
        var held = await HeldRolesAsync(actor, role, cancellationToken);
        var any = held.Contains(Roles.Supervisor) || held.Contains(Roles.TechnicalAdmin);
        return await unitOfWork.Session.Query<ReviewTask>().AnyAsync(t => t.Status == ReviewTaskStatus.Open && (any || held.Contains(t.RequiredRole)), cancellationToken);
    }

    /// <summary>
    /// OP item 3: "Claim next" assigns the first unclaimed case in queue order whose task the person may take; no picking.
    /// Two officers pressing at once never get the same case: the row is locked and a locked row is skipped.
    /// </summary>
    /// <returns>The application claimed, or null when nothing is waiting.</returns>
    public async Task<Guid?> ClaimNextAsync(string actor, string role, CancellationToken cancellationToken)
    {
        var held = await HeldRolesAsync(actor, role, cancellationToken);
        var any = held.Contains(Roles.Supervisor) || held.Contains(Roles.TechnicalAdmin);
        var session = unitOfWork.Session;
        var roleFilter = any ? string.Empty : "AND t.required_role IN (:roles) ";
        var sql = "SELECT CAST(t.id AS text) AS task_id FROM review_task t JOIN destination_application a ON a.id = t.application_id "
            + $"WHERE t.status = 'Open' {roleFilter}"
            + "ORDER BY (a.decision_due_at IS NULL), a.decision_due_at, a.priority DESC, a.expedited DESC, a.received_at, a.id "
            + "LIMIT 1 FOR UPDATE OF t SKIP LOCKED";
        var query = session.CreateSQLQuery(sql).AddScalar("task_id", global::NHibernate.NHibernateUtil.String);
        if (!any)
        {
            query.SetParameterList("roles", held.Distinct().ToArray());
        }

        var found = await query.UniqueResultAsync<string?>(cancellationToken);
        if (found is null)
        {
            return null;
        }

        var task = await session.GetAsync<ReviewTask>(Guid.Parse(found), cancellationToken);
        var now = timeProvider.GetUtcNow();
        task.Status = ReviewTaskStatus.Claimed;
        task.ClaimedBy = actor;
        task.ClaimedAt = now;
        task.LastActivityAt = now;
        await audit.AppendAsync(session, new AuditEntry(actor, "review-task.claimed", AuditOutcomes.Succeeded, TargetType: nameof(ReviewTask), TargetId: task.Id.ToString(), Reason: "claim next"), cancellationToken);
        return task.ApplicationId;
    }

    /// <summary>The person who claimed a case lets go of it (ADR-055), or a supervisor releases anyone's claim with a reason (OP item 7).</summary>
    public async Task ReleaseAsync(Guid applicationId, string actor, CancellationToken cancellationToken, bool supervisor = false, string? reason = null)
    {
        var task = await OpenTaskAsync(applicationId, cancellationToken);
        if (task.Status != ReviewTaskStatus.Claimed)
        {
            throw ServiceProblemException.Conflict("not-claimed", "the case is not claimed");
        }

        var own = task.ClaimedBy == actor;
        if (!own && !supervisor)
        {
            throw ServiceProblemException.Conflict("not-claimed-by-you", "only the person who claimed the case, or a supervisor, can release it");
        }

        if (!own && string.IsNullOrWhiteSpace(reason))
        {
            throw ServiceProblemException.Invalid("reason-required", "releasing another person's claim needs a reason");
        }

        var previous = task.ClaimedBy;
        task.Status = ReviewTaskStatus.Open;
        task.ClaimedBy = null;
        task.ClaimedAt = null;
        task.LastActivityAt = null;
        await audit.AppendAsync(unitOfWork.Session, new AuditEntry(actor, own ? "review-task.released" : "review-task.released-by-supervisor", AuditOutcomes.Succeeded, TargetType: nameof(ReviewTask), TargetId: task.Id.ToString(),
            Reason: own ? reason : $"claim of {previous} released: {reason!.Trim()}"), cancellationToken);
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
            .Select(a => new { a.Id, a.DisplayName, a.Email, a.Role }).ToListAsync(cancellationToken);
        var result = new List<Identity.StaffRef>();
        foreach (var a in accounts)
        {
            if (MayTake(task, await HeldRolesAsync(a.Id.ToString(), a.Role, cancellationToken)))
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

        if (!MayTake(task, await HeldRolesAsync(account.Id.ToString(), account.Role, cancellationToken)))
        {
            throw ServiceProblemException.Invalid("assignee-role", $"this task needs the {task.RequiredRole} role");
        }

        var now = timeProvider.GetUtcNow();
        var previous = task.ClaimedBy;
        task.Status = ReviewTaskStatus.Claimed;
        task.ClaimedBy = account.Id.ToString();
        task.ClaimedAt = now;
        task.LastActivityAt = now;
        await audit.AppendAsync(session, new AuditEntry(actor, "review-task.reassigned", AuditOutcomes.Succeeded, TargetType: nameof(ReviewTask), TargetId: task.Id.ToString(),
            Reason: $"{previous ?? "unclaimed"} -> {account.Id}: {reason.Trim()}"), cancellationToken);
    }

    /// <summary>
    /// OP item 6: a decision, an information request or a hit resolution needs the open task claimed by the person acting
    /// (or, for hits, a supervisor). With no open officer task (for example a refusal while information is requested) there is nothing to claim.
    /// </summary>
    internal async Task<ReviewTask?> RequireClaimAsync(Guid applicationId, string actor, bool supervisorMay, CancellationToken cancellationToken)
    {
        var task = await unitOfWork.Session.Query<ReviewTask>().Where(t => t.ApplicationId == applicationId && (t.Status == ReviewTaskStatus.Open || t.Status == ReviewTaskStatus.Claimed)).FirstOrDefaultAsync(cancellationToken);
        if (task is null)
        {
            return null;
        }

        if (task.Status == ReviewTaskStatus.Claimed && task.ClaimedBy == actor)
        {
            task.LastActivityAt = timeProvider.GetUtcNow();
            return task;
        }

        if (supervisorMay)
        {
            return task;
        }

        throw task.Status == ReviewTaskStatus.Open
            ? ServiceProblemException.Conflict("claim-first", "claim the case before acting on it")
            : ServiceProblemException.Conflict("claimed", "another officer has claimed this case");
    }

    /// <summary>OP item 7: releases claims idle longer than the country's setting. Run by the node's job worker.</summary>
    public async Task<int> ReleaseIdleClaimsAsync(CancellationToken cancellationToken)
    {
        var handling = (await settings.GetAsync(cancellationToken)).Body.CaseHandling ?? new Settings.CaseHandlingSettings();
        if (handling.ClaimIdleHours is not { } hours)
        {
            return 0;
        }

        var cutoff = timeProvider.GetUtcNow().AddHours(-hours);
        var session = unitOfWork.Session;
        var idle = await session.Query<ReviewTask>().Where(t => t.Status == ReviewTaskStatus.Claimed && (t.LastActivityAt ?? t.ClaimedAt ?? t.CreatedAt) < cutoff).Take(200).ToListAsync(cancellationToken);
        foreach (var task in idle)
        {
            var previous = task.ClaimedBy;
            task.Status = ReviewTaskStatus.Open;
            task.ClaimedBy = null;
            task.ClaimedAt = null;
            task.LastActivityAt = null;
            await audit.AppendAsync(session, new AuditEntry("system:claim-release", "review-task.released-idle", AuditOutcomes.Succeeded, TargetType: nameof(ReviewTask), TargetId: task.Id.ToString(),
                Reason: $"claim of {previous} idle over {hours} hours"), cancellationToken);
        }

        return idle.Count;
    }
}
