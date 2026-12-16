using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NHibernate;
using Vnti.Infra.Integration;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Attachments;
using Vnti.Infra.Services.Cards;
using Vnti.Infra.Services.Catalogue;
using Vnti.Infra.Services.Exchange;
using Vnti.Infra.Services.Financial;
using Vnti.Infra.Services.Identity;
using Vnti.Infra.Services.Notifications;
using Vnti.Infra.Services.Travellers;
using Vnti.Infra.Services.Trust;
using Vnti.Infra.Services.Wallet;
using Vnti.Infra.Settings;

namespace Vnti.Api.Common;

/// <summary>
/// Applies the retention settings (FR-AUD-004) on a schedule: purges delivered outbox rows and old
/// inbox ids in every store of this process and, in the home, erases profiles whose approved deletion
/// passed its hold period. Each step runs in its own transaction and is safe to repeat.
/// </summary>
public sealed partial class RetentionWorker(
    IReadOnlyList<ISessionFactory> stores,
    IServiceScopeFactory scopes,
    RetentionOptions options,
    TimeSpan interval,
    TimeProvider timeProvider,
    ILogger<RetentionWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunOnceAsync(stoppingToken);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                LogFailure(logger, e);
            }

            try
            {
                await Task.Delay(interval, timeProvider, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    /// <summary>One retention pass. Public for tests.</summary>
    public async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        await using var lease = await Vnti.Infra.NHibernate.JobLease.TryAcquireAsync(stores[0], "retention", cancellationToken);
        if (lease is null)
        {
            return;
        }

        var cutoff = timeProvider.GetUtcNow().AddDays(-options.MessagingDays);
        foreach (var store in stores)
        {
            using var session = store.OpenSession();
            using var transaction = session.BeginTransaction();
            var outbox = await session.CreateQuery("delete from OutboxMessage m where m.DispatchedAt < :cutoff").SetParameter("cutoff", cutoff).ExecuteUpdateAsync(cancellationToken);
            var inbox = await session.CreateQuery("delete from InboxMessage m where m.ReceivedAt < :cutoff").SetParameter("cutoff", cutoff).ExecuteUpdateAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            if (outbox + inbox > 0)
            {
                LogPurged(logger, outbox, inbox);
            }
        }

        using var scope = scopes.CreateScope();
        if (scope.ServiceProvider.GetService<SvcDataRights>() is { } rights)
        {
            var unitOfWork = scope.ServiceProvider.GetRequiredKeyedService<Vnti.Infra.NHibernate.UnitOfWork>(Federation.MessageDispatcher.VaultStoreKey);
            var erased = await rights.EraseDueAsync(cancellationToken);
            await unitOfWork.CommitAsync(cancellationToken);
            if (erased > 0)
            {
                LogErased(logger, erased);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Retention pass failed")]
    private static partial void LogFailure(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "Retention purged {Outbox} outbox rows and {Inbox} inbox ids")]
    private static partial void LogPurged(ILogger logger, int outbox, int inbox);

    [LoggerMessage(Level = LogLevel.Information, Message = "Retention erased {Count} profiles after their deletion hold")]
    private static partial void LogErased(ILogger logger, int count);
}
