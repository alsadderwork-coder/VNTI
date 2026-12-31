using NHibernate.Linq;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Assessments;
using Vnti.Infra.Services.Authorisations;
using Vnti.Infra.Services.Catalogue;
using Vnti.Infra.Services.Exchange;
using Vnti.Infra.Services.Integrations;
using Vnti.Infra.Services.Movement;
using Vnti.Infra.Services.Notifications;
using Vnti.Infra.Services.Payments;
using Vnti.Infra.Services.Scheduling;
using Vnti.Infra.Services.Trips;
using Vnti.Infra.Services.Wallet;
using Vnti.Infra.Settings;

namespace Vnti.Infra.Services.Reporting;

public sealed record CountRow(string Key, int Count);

public sealed record ProcessingTime(int Decided, double? AverageHours, double? MedianHours, double? P90Hours);

public sealed record QueueAge(int OpenTasks, int Unclaimed, DateTimeOffset? OldestOpenSince, double? OldestAgeHours);

public sealed record IntegrationHealth(string CheckKind, int Completed, int Unavailable, DateTimeOffset? LastUnavailableAt);

/// <summary>Decision targets per tier (FR-PAY-014): decided in the period within target, and open cases past their target now.</summary>
public sealed record TargetRow(string Tier, int Decided, int WithinTarget, int OpenOverdue);

public sealed record MessagingHealth(int Pending, int Retrying, int Parked, DateTimeOffset? OldestPendingSince);

public sealed record NodeReport(
    DateTimeOffset From,
    DateTimeOffset To,
    DateTimeOffset GeneratedAt,
    int ApplicationsReceived,
    IReadOnlyList<CountRow> ApplicationsByStatus,
    IReadOnlyList<CountRow> ApplicationsByProduct,
    IReadOnlyList<CountRow> Decisions,
    ProcessingTime ProcessingTime,
    QueueAge Queue,
    int PendingExternalChecks,
    IReadOnlyList<CountRow> Payments,
    IReadOnlyList<CountRow> Credentials,
    IReadOnlyList<IntegrationHealth> Integrations,
    MessagingHealth Messaging,
    IReadOnlyList<TargetRow>? Targets = null);

/// <summary>
/// Operational dashboard and period report of one destination (FR-ADM-003, FR-ADM-004). Reads only
/// this node's store, so every figure is country-scoped by construction. Counts only: no traveller
/// data leaves this report.
/// </summary>
public sealed class SvcNodeReports(UnitOfWork unitOfWork, TimeProvider timeProvider, CaseAccess access)
{
    private static readonly bool[] Tiers = [false, true];

    public async Task<NodeReport> BuildAsync(DateTimeOffset? from, DateTimeOffset? to, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var end = to ?? now;
        var start = from ?? end.AddDays(-30);
        var session = unitOfWork.Session;

        var received = await access.Counted(session.Query<DestinationApplication>())
            .Where(a => a.ReceivedAt >= start && a.ReceivedAt < end && !a.Discarded)
            .Select(a => new { a.Status, a.ProductCode, a.ReceivedAt, a.DecidedAt, a.DecisionDueAt, a.Expedited })
            .ToListAsync(cancellationToken);

        var openOverdue = await access.Counted(session.Query<DestinationApplication>())
            .Where(a => a.DecidedAt == null && a.DecisionPausedAt == null && a.DecisionDueAt != null && a.DecisionDueAt < now)
            .Select(a => a.Expedited)
            .ToListAsync(cancellationToken);

        // ADR-095: a person who works on one kind of case counts only that kind.
        var all = access.CountsAll;
        var counted = access.Counted(session.Query<DestinationApplication>());
        var decisions = await session.Query<Decision>()
            .Where(d => all || counted.Any(a => a.Id == d.ApplicationId))
            .Where(d => d.DecidedAt >= start && d.DecidedAt < end)
            .Select(d => new { d.Outcome, d.Automated })
            .ToListAsync(cancellationToken);

        var decidedDurations = received.Where(a => a.DecidedAt is not null)
            .Select(a => (a.DecidedAt!.Value - a.ReceivedAt).TotalHours)
            .Order()
            .ToList();

        var openTasks = await session.Query<ReviewTask>()
            .Where(t => all || counted.Any(a => a.Id == t.ApplicationId))
            .Where(t => (t.Status == ReviewTaskStatus.Open || t.Status == ReviewTaskStatus.Claimed))
            .Select(t => new { t.Status, t.CreatedAt })
            .ToListAsync(cancellationToken);
        var oldest = openTasks.Count == 0 ? (DateTimeOffset?)null : openTasks.Min(t => t.CreatedAt);

        var inAssessment = await access.Counted(session.Query<DestinationApplication>())
            .CountAsync(a => a.Status == ApplicationStatus.InAssessment, cancellationToken);

        var payments = await session.Query<PaymentOrder>()
            .Where(p => all || counted.Any(a => a.Id == p.ApplicationId))
            .Where(p => p.CreatedAt >= start && p.CreatedAt < end)
            .Select(p => p.Status)
            .ToListAsync(cancellationToken);

        var credentials = await session.Query<Authorisation>()
            .Where(c => all || counted.Any(a => a.Id == c.ApplicationId))
            .Select(a => new { a.Status, a.ValidUntil })
            .ToListAsync(cancellationToken);

        var checks = await session.Query<ExternalCheck>()
            .Where(c => c.CompletedAt >= start && c.CompletedAt < end)
            .Select(c => new { c.CheckKind, c.Status, c.CompletedAt })
            .ToListAsync(cancellationToken);

        var outbox = await session.Query<OutboxMessage>()
            .Where(m => m.DispatchedAt == null)
            .Select(m => new { m.Attempts, m.CreatedAt, m.NextAttemptAt })
            .ToListAsync(cancellationToken);
        var parkedAfter = now.AddYears(10);

        return new NodeReport(
            start,
            end,
            now,
            received.Count,
            Count(received.Select(a => a.Status.ToString())),
            Count(received.Select(a => a.ProductCode)),
            Count(decisions.Select(d => $"{d.Outcome} ({(d.Automated ? "automated" : "officer")})")),
            new ProcessingTime(
                decidedDurations.Count,
                decidedDurations.Count == 0 ? null : Math.Round(decidedDurations.Average(), 2),
                Percentile(decidedDurations, 0.5),
                Percentile(decidedDurations, 0.9)),
            new QueueAge(
                openTasks.Count,
                openTasks.Count(t => t.Status == ReviewTaskStatus.Open),
                oldest,
                oldest is null ? null : Math.Round((now - oldest.Value).TotalHours, 2)),
            inAssessment,
            Count(payments.Select(p => p.ToString())),
            Count(credentials.Select(c => c.Status == AuthorisationStatus.Active && c.ValidUntil <= now ? "Expired" : c.Status.ToString())),
            checks.GroupBy(c => c.CheckKind)
                .Select(g => new IntegrationHealth(
                    g.Key,
                    g.Count(c => c.Status == CheckStatus.Completed),
                    g.Count(c => c.Status == CheckStatus.Unavailable),
                    g.Where(c => c.Status == CheckStatus.Unavailable).Select(c => (DateTimeOffset?)c.CompletedAt).Max()))
                .OrderBy(h => h.CheckKind, StringComparer.Ordinal)
                .ToList(),
            new MessagingHealth(
                outbox.Count(m => m.Attempts == 0),
                outbox.Count(m => m.Attempts > 0 && m.NextAttemptAt < parkedAfter),
                outbox.Count(m => m.NextAttemptAt >= parkedAfter),
                outbox.Count == 0 ? null : outbox.Min(m => m.CreatedAt)),
            [.. Tiers
                .Select(expedited => (expedited, withTarget: received.Where(a => a.Expedited == expedited && a.DecisionDueAt is not null).ToList()))
                .Where(t => t.withTarget.Count > 0 || openOverdue.Contains(t.expedited))
                .Select(t => new TargetRow(
                    t.expedited ? "Expedited" : "Standard",
                    t.withTarget.Count(a => a.DecidedAt is not null),
                    t.withTarget.Count(a => a.DecidedAt is not null && a.DecidedAt <= a.DecisionDueAt),
                    openOverdue.Count(e => e == t.expedited)))]);
    }

    private static List<CountRow> Count(IEnumerable<string> keys) =>
        keys.GroupBy(k => k, StringComparer.Ordinal)
            .Select(g => new CountRow(g.Key, g.Count()))
            .OrderByDescending(r => r.Count)
            .ThenBy(r => r.Key, StringComparer.Ordinal)
            .ToList();

    private static double? Percentile(List<double> sorted, double p)
    {
        if (sorted.Count == 0)
        {
            return null;
        }

        var index = (int)Math.Ceiling(p * sorted.Count) - 1;
        return Math.Round(sorted[Math.Clamp(index, 0, sorted.Count - 1)], 2);
    }
}
