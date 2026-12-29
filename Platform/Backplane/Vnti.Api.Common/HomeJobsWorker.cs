using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Vnti.Infra.Integration;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Attachments;
using Vnti.Infra.Services.Cards;
using Vnti.Infra.Services.Exchange;
using Vnti.Infra.Services.Financial;
using Vnti.Infra.Services.Identity;
using Vnti.Infra.Services.Notifications;
using Vnti.Infra.Services.Travellers;
using Vnti.Infra.Services.Trips;
using Vnti.Infra.Services.Wallet;
using Vnti.Infra.Settings;

namespace Vnti.Api.Common;

/// <summary>
/// Runs the home service's timed work: one reminder per authorisation that expires soon (ADR-028) and the state of
/// card print orders (ADR-035) and scheduled PKD pulls (ADR-057). A
/// cluster-wide lease on the vault store keeps replicas from sending the same reminders twice.
/// </summary>
public sealed partial class HomeJobsWorker(NHibernate.ISessionFactory vaultStore, IServiceScopeFactory scopes, TimeSpan interval, TimeProvider timeProvider, ILogger<HomeJobsWorker> logger) : BackgroundService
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

    /// <summary>One pass, skipped when another replica holds the lease. Returns the reminders sent. Public for tests.</summary>
    public async Task<int> RunOnceAsync(CancellationToken cancellationToken)
    {
        await using var lease = await JobLease.TryAcquireAsync(vaultStore, "home-jobs", cancellationToken);
        if (lease is null)
        {
            return 0;
        }

        using var scope = scopes.CreateScope();
        var sent = await scope.ServiceProvider.GetRequiredService<SvcSubmissions>().SendExpiryRemindersAsync(cancellationToken);
        // ADR-087: before the reminders, so an ended trip is not reminded as waiting.
        await scope.ServiceProvider.GetRequiredService<SvcTrips>().EndLateTripsAsync(cancellationToken);
        // O15: one reminder per declared trip shortly before arrival, with the destination's current answer.
        sent += await scope.ServiceProvider.GetRequiredService<SvcTrips>().SendArrivalRemindersAsync(cancellationToken);
        // ADR-035: submit print orders the bureau did not take and read the state of open ones.
        await scope.ServiceProvider.GetRequiredService<SvcCards>().RefreshOrdersAsync(null, cancellationToken);
        // ADR-040: uploads that were never sent with an application are not kept.
        await scope.ServiceProvider.GetRequiredService<SvcAttachments>().PurgeUnsentAsync(cancellationToken);
        await scope.ServiceProvider.GetRequiredService<SvcFacePhotos>().PurgeTripsAsync(cancellationToken);
        // ADR-083: chip reads whose identity check never came.
        await scope.ServiceProvider.GetRequiredService<SvcProfile>().PurgeChipReadsAsync(cancellationToken);
        await scope.ServiceProvider.GetRequiredKeyedService<UnitOfWork>(Federation.MessageDispatcher.VaultStoreKey).CommitAsync(cancellationToken);
        // ADR-057: PKD sources whose interval has passed; new certificates wait for approval in the home store.
        await scope.ServiceProvider.GetRequiredService<Vnti.Infra.Services.Trust.SvcPkdSync>().PullDueAsync(cancellationToken);
        await scope.ServiceProvider.GetRequiredService<UnitOfWork>().CommitAsync(cancellationToken);
        return sent;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Home scheduled jobs failed")]
    private static partial void LogFailure(ILogger logger, Exception exception);
}
