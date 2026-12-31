using NHibernate.Linq;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Core.Services.Messaging;
using Vnti.Core.Services.Security;
using Vnti.Infra.NHibernate;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Identity;

namespace Vnti.Infra.Services.Notifications;

public sealed record StaffNotificationView(Guid Id, Guid? ApplicationId, string? ApplicationNumber, string Message, DateTimeOffset CreatedAt, DateTimeOffset? ReadAt, string? Code = null);

public sealed record StaffNotificationsView(int Unread, IReadOnlyList<StaffNotificationView> Items);

/// <summary>
/// ADR-071 (Ahmad 21 Dec 2026): workflow Notification steps that tell this country's officers. The officer who has
/// claimed the case is told; when nobody has, every active officer account holding the step's role (main or extra).
/// </summary>
public sealed class SvcStaffNotifications(UnitOfWork unitOfWork, TimeProvider timeProvider, CaseAccess access)
{
    public const int MaxRecipients = 200;
    public const int PageSize = 30;

    /// <summary>Leaves the message for the recipients; returns how many were told.</summary>
    public async Task<int> NotifyAsync(DestinationApplication application, string role, string message, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var recipients = await RecipientsAsync(application, role, cancellationToken);
        var now = timeProvider.GetUtcNow();
        foreach (var recipient in recipients)
        {
            await session.SaveAsync(StaffNotification.Create(Guid.CreateVersion7(), recipient, application.Id, application.ApplicationNumber, message, now), cancellationToken);
        }

        return recipients.Count;
    }

    /// <summary>
    /// ADR-094: tells every active person of the country who holds both permissions, whoever has the case, except the one who
    /// acted. <paramref name="code"/> lets the portal show the message in the reader's language.
    /// </summary>
    public async Task<int> NotifyHoldersAsync(DestinationApplication application, string permission, string read, string code, string message, string except, CancellationToken cancellationToken)
    {
        var holders = await HoldersAsync(held => held.Contains(permission) && held.Contains(read), except, cancellationToken);
        foreach (var id in holders)
        {
            await TellAsync(application, id, code, message, cancellationToken);
        }

        return holders.Count;
    }

    /// <summary>
    /// ADR-097: tells the other holders of the trust store permission what a colleague or a scheduled pull brought in. The
    /// message holds no case and no traveller.
    /// </summary>
    public async Task TrustStoreChangedAsync(TrustStoreChangedV1 change, CancellationToken cancellationToken)
    {
        var who = Guid.TryParse(change.Actor, out var id) ? (await unitOfWork.Session.GetAsync<UserAccount>(id, cancellationToken))?.DisplayName : null;
        var message = $"{(who is null ? string.Empty : $"{who}: ")}{change.Certificates} ({string.Join(", ", change.Issuers.Take(20))}{(change.Issuers.Count > 20 ? ", ..." : string.Empty)})";
        foreach (var recipient in await HoldersAsync(held => held.Contains(Permissions.ProfilesTrustStore), change.Actor, cancellationToken))
        {
            var notification = StaffNotification.Create(Guid.CreateVersion7(), recipient, null, null, message, timeProvider.GetUtcNow());
            notification.Code = $"trust-store-{change.Change}";
            await unitOfWork.Session.SaveAsync(notification, cancellationToken);
        }
    }

    /// <summary>ADR-098: the active supervisors who may read cases of this kind.</summary>
    public Task<List<string>> SupervisorsAsync(string read, CancellationToken cancellationToken) =>
        HoldersAsync(held => held.Contains(Permissions.ApplicationsSupervise) && held.Contains(read), string.Empty, cancellationToken);

    private async Task<List<string>> HoldersAsync(Func<IReadOnlyCollection<string>, bool> tells, string except, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var now = timeProvider.GetUtcNow();
        var holders = new List<string>();
        foreach (var account in await session.Query<UserAccount>().Where(a => a.Kind == AccountKind.Officer && a.Active).ToListAsync(cancellationToken))
        {
            var id = account.Id.ToString();
            if (holders.Count == MaxRecipients)
            {
                break;
            }

            if (id != except && tells(await AccessResolver.EffectiveAsync(session, account, now, cancellationToken)))
            {
                holders.Add(id);
            }
        }

        return holders;
    }

    /// <summary>Tells one person; nothing happens for an actor that is not a person of this country.</summary>
    public async Task TellAsync(DestinationApplication application, string recipient, string code, string message, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(recipient, out _))
        {
            return;
        }

        var notification = StaffNotification.Create(Guid.CreateVersion7(), recipient, application.Id, application.ApplicationNumber, message, timeProvider.GetUtcNow());
        notification.Code = code;
        await unitOfWork.Session.SaveAsync(notification, cancellationToken);
    }

    public async Task<StaffNotificationsView> MineAsync(string recipient, CancellationToken cancellationToken)
    {
        var query = unitOfWork.Session.Query<StaffNotification>().Where(n => n.Recipient == recipient);
        var unread = await query.Where(n => n.ReadAt == null).CountAsync(cancellationToken);
        var items = await query.OrderByDescending(n => n.CreatedAt).Take(PageSize).ToListAsync(cancellationToken);
        return new StaffNotificationsView(unread, items.Select(n => new StaffNotificationView(n.Id, n.ApplicationId, n.ApplicationNumber, n.Message, n.CreatedAt, n.ReadAt, n.Code)).ToList());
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

    private async Task<IReadOnlyList<string>> RecipientsAsync(DestinationApplication application, string role, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var claimed = await session.Query<ReviewTask>()
            .Where(t => t.ApplicationId == application.Id && t.Status == ReviewTaskStatus.Claimed && t.ClaimedBy != null)
            .Select(t => t.ClaimedBy!)
            .FirstOrDefaultAsync(cancellationToken);
        if (claimed is not null)
        {
            return [claimed];
        }

        // The node's database holds only this country's staff accounts.
        var accounts = await session.Query<UserAccount>()
            .Where(a => a.Kind == AccountKind.Officer && a.Active)
            .ToListAsync(cancellationToken);
        var read = access.ReadPermissionOf(application.Nationality);
        var result = new List<string>();
        foreach (var account in accounts)
        {
            var holds = account.Role == role
                || (await AccessResolver.AttributesAsync(session, account.Id, cancellationToken) is { } access && AccessResolver.Parse(access.ExtraRolesJson).Contains(role));
            // ADR-095: nobody is told about a case they may not open.
            if (holds && (await AccessResolver.EffectiveAsync(session, account, timeProvider.GetUtcNow(), cancellationToken)).Contains(read))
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
