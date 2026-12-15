using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Vnti.Infra.Persistence;
using Vnti.Infra.Services.Home;

namespace Vnti.Api.Common;

/// <summary>
/// Runs the Platform Home's timed work: one reminder per authorisation that expires soon (ADR-028). A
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
        await scope.ServiceProvider.GetRequiredKeyedService<UnitOfWork>(Federation.MessageDispatcher.VaultStoreKey).CommitAsync(cancellationToken);
        return sent;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Home scheduled jobs failed")]
    private static partial void LogFailure(ILogger logger, Exception exception);
}
