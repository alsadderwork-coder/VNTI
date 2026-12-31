using NHibernate.Linq;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Security;
using Vnti.Infra.NHibernate;
using Vnti.Infra.Services.Notifications;

namespace Vnti.Infra.Services.Applications;

/// <summary>
/// ADR-098: tells the staff that the time to decide a case runs out: when its last quarter begins the officer who holds the
/// case and the supervisors, when it is over the supervisors again. Once each; nothing is decided by itself.
/// </summary>
public sealed class SvcDecisionNotices(UnitOfWork unitOfWork, SvcStaffNotifications notifications, CaseAccess access, TimeProvider timeProvider)
{
    public const string Soon = "decision-soon";
    public const string Late = "decision-late";
    private const int Batch = 100;

    public async Task<int> TellAsync(CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var now = timeProvider.GetUtcNow();
        var open = session.Query<DestinationApplication>().Where(a => a.DecidedAt == null && !a.Discarded && a.DecisionPausedAt == null && a.DecisionDueAt != null
            && ((a.DecisionDueAt < now && a.DecisionLateToldAt == null) || (a.DecisionWarnAt < now && a.DecisionWarnedAt == null)));
        var due = await open.OrderBy(a => a.DecisionDueAt).Take(Batch).ToListAsync(cancellationToken);
        foreach (var application in due)
        {
            var late = application.DecisionDueAt < now;
            application.DecisionWarnedAt ??= now;
            application.DecisionLateToldAt = late ? now : null;
            var told = new List<string>();
            if (!late && await session.Query<ReviewTask>().Where(t => t.ApplicationId == application.Id && t.Status == ReviewTaskStatus.Claimed).Select(t => t.ClaimedBy).FirstOrDefaultAsync(cancellationToken) is { } holder)
            {
                told.Add(holder);
            }

            told.AddRange(await notifications.SupervisorsAsync(access.ReadPermissionOf(application.Nationality), cancellationToken));
            foreach (var recipient in told.Distinct(StringComparer.Ordinal))
            {
                await notifications.TellAsync(application, recipient, late ? Late : Soon,
                    late ? $"The time to decide {application.ApplicationNumber} is over" : $"The time to decide {application.ApplicationNumber} ends soon", cancellationToken);
            }
        }

        return due.Count;
    }
}
