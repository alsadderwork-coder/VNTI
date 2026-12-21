using NHibernate.Linq;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Infra.NHibernate;
using Vnti.Infra.Services.Identity;

namespace Vnti.Infra.Services.Notifications;

public sealed record StaffNotificationView(Guid Id, Guid? ApplicationId, string? ApplicationNumber, string Message, DateTimeOffset CreatedAt, DateTimeOffset? ReadAt);

public sealed record StaffNotificationsView(int Unread, IReadOnlyList<StaffNotificationView> Items);

/// <summary>
/// ADR-071 (Ahmad 21 Dec 2026): workflow Notification steps that tell this country's officers. The officer who has
/// claimed the case is told; when nobody has, every active officer account holding the step's role (main or extra).
/// </summary>
public sealed class SvcStaffNotifications(UnitOfWork unitOfWork, TimeProvider timeProvider)
{
    public const int MaxRecipients = 200;
    public const int PageSize = 30;

    /// <summary>Leaves the message for the recipients; returns how many were told.</summary>
    public async Task<int> NotifyAsync(DestinationApplication application, string role, string message, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var recipients = await RecipientsAsync(application.Id, role, cancellationToken);
        var now = timeProvider.GetUtcNow();
        foreach (var recipient in recipients)
        {
            await session.SaveAsync(StaffNotification.Create(Guid.CreateVersion7(), recipient, application.Id, application.ApplicationNumber, message, now), cancellationToken);
        }

        return recipients.Count;
    }

    public async Task<StaffNotificationsView> MineAsync(string recipient, CancellationToken cancellationToken)
    {
        var query = unitOfWork.Session.Query<StaffNotification>().Where(n => n.Recipient == recipient);
        var unread = await query.Where(n => n.ReadAt == null).CountAsync(cancellationToken);
        var items = await query.OrderByDescending(n => n.CreatedAt).Take(PageSize).ToListAsync(cancellationToken);
        return new StaffNotificationsView(unread, items.Select(n => new StaffNotificationView(n.Id, n.ApplicationId, n.ApplicationNumber, n.Message, n.CreatedAt, n.ReadAt)).ToList());
    }

    public async Task MarkReadAsync(Guid id, string recipient, CancellationToken cancellationToken)
    {
        var item = await unitOfWork.Session.GetAsync<StaffNotification>(id, cancellationToken);
        if (item is null || item.Recipient != recipient)
        {
            throw ServiceProblemException.NotFound("notification");
        }

        item.ReadAt ??= timeProvider.GetUtcNow();
    }

    public async Task MarkAllReadAsync(string recipient, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        foreach (var item in await unitOfWork.Session.Query<StaffNotification>().Where(n => n.Recipient == recipient && n.ReadAt == null).ToListAsync(cancellationToken))
        {
            item.ReadAt = now;
        }
    }

    private async Task<IReadOnlyList<string>> RecipientsAsync(Guid applicationId, string role, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var claimed = await session.Query<ReviewTask>()
            .Where(t => t.ApplicationId == applicationId && t.Status == ReviewTaskStatus.Claimed && t.ClaimedBy != null)
            .Select(t => t.ClaimedBy!)
            .FirstOrDefaultAsync(cancellationToken);
        if (claimed is not null)
        {
            return [claimed];
        }

        // The node's database holds only this country's staff accounts.
        var accounts = await session.Query<UserAccount>()
            .Where(a => a.Kind == AccountKind.Officer && a.Active)
            .Select(a => new { a.Id, a.Role })
            .ToListAsync(cancellationToken);
        var result = new List<string>();
        foreach (var account in accounts)
        {
            var holds = account.Role == role
                || (await AccessResolver.AttributesAsync(session, account.Id, cancellationToken) is { } access && AccessResolver.Parse(access.ExtraRolesJson).Contains(role));
            if (holds)
            {
                result.Add(account.Id.ToString());
                if (result.Count == MaxRecipients)
                {
                    break;
                }
            }
        }

        return result;
    }
}
