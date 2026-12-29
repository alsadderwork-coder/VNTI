using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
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
using Vnti.Infra.Services.Reporting;
using Vnti.Infra.Services.Scheduling;
using Vnti.Infra.Services.Wallet;
using Vnti.Infra.Settings;

namespace Vnti.Api.Common;

/// <summary>
/// Runs a National Node's timed work: expiry of unanswered information requests, expiry of
/// authorisations, workflow timers and wait timeouts (ADR-007), and scheduled re-screening (FR-SEC-010). Every item runs in its own scope and
/// transaction, so one failure never blocks the others; the next pass retries it. A cluster-wide
/// lease (<see cref="JobLease"/>) keeps replicas from running the same pass twice.
/// </summary>
public sealed partial class NodeJobsWorker(NHibernate.ISessionFactory store, IServiceScopeFactory scopes, TimeSpan interval, TimeProvider timeProvider, ILogger<NodeJobsWorker> logger) : BackgroundService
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
                LogFailure(logger, "pass", e);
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

    /// <summary>One pass over every job, skipped when another replica holds the lease. Public for tests.</summary>
    public async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        await using var lease = await JobLease.TryAcquireAsync(store, "node-jobs", cancellationToken);
        if (lease is null)
        {
            LogSkipped(logger);
            return;
        }

        await RunAsync("information-request expiry", (jobs, ct) => jobs.DueInformationRequestsAsync(ct), (jobs, id, ct) => jobs.ExpireInformationRequestAsync(id, ct), cancellationToken);
        await RunAsync("authorisation expiry", (jobs, ct) => jobs.DueExpiriesAsync(ct), (jobs, id, ct) => jobs.ExpireAuthorisationAsync(id, ct), cancellationToken);
        await RunAsync("suspension end", (jobs, ct) => jobs.DueReinstatementsAsync(ct), (jobs, id, ct) => jobs.ReinstateAuthorisationAsync(id, ct), cancellationToken);
        await RunAsync("workflow waits", (jobs, ct) => jobs.Workflow.DueWaitsAsync(ct), (jobs, id, ct) => jobs.Workflow.FireDueWaitAsync(id, ct), cancellationToken);
        await RunAsync("border write-back", (jobs, ct) => jobs.Border.DueAsync(ct), (jobs, id, ct) => jobs.Border.SyncAsync(id, ct), cancellationToken);
        await RunAsync("national registration", (jobs, ct) => jobs.National.DueAsync(ct), (jobs, id, ct) => jobs.National.SyncAsync(id, ct), cancellationToken);
        await RunAsync("entry rights", (jobs, ct) => jobs.EntryRights.DueAsync(ct), (jobs, id, ct) => jobs.EntryRights.ProcessAsync(id, ct), cancellationToken);
        await RunAsync("discarded application refunds", (jobs, ct) => jobs.Payments.DueDiscardRefundsAsync(ct), (jobs, id, ct) => jobs.Payments.RefundDiscardedAsync(id, ct), cancellationToken);
        await RunAsync("member share refunds", (jobs, ct) => jobs.Payments.DueMemberShareRefundsAsync(ct), (jobs, id, ct) => jobs.Payments.RefundMemberShareAsync(id, ct), cancellationToken);
        await RunAsync("re-screening", (jobs, ct) => jobs.DueRescreeningsAsync(ct), (jobs, id, ct) => jobs.RescreenAsync(id, ct), cancellationToken);
        await RunAsync("case retention", (jobs, ct) => jobs.Retention.DueRedactionsAsync(ct), (jobs, id, ct) => jobs.Retention.RedactAsync(id, ct), cancellationToken);
        await RunAsync("movement retention", (jobs, ct) => jobs.Retention.DueMovementPurgesAsync(ct), (jobs, id, ct) => jobs.Retention.PurgeMovementAsync(id, ct), cancellationToken);
        await RunBatchAsync("idle claim release", (sp, ct) => sp.GetRequiredService<Infra.Services.Applications.SvcCaseReview>().ReleaseIdleClaimsAsync(ct), cancellationToken);
    }

    /// <summary>A job that handles its own batch in one transaction (OP item 7 idle claims).</summary>
    private async Task RunBatchAsync(string job, Func<IServiceProvider, CancellationToken, Task<int>> run, CancellationToken cancellationToken)
    {
        try
        {
            using var scope = scopes.CreateScope();
            await run(scope.ServiceProvider, cancellationToken);
            await scope.ServiceProvider.GetRequiredService<UnitOfWork>().CommitAsync(cancellationToken);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            LogFailure(logger, job, e);
        }
    }

    private async Task RunAsync(
        string job,
        Func<SvcScheduledJobs, CancellationToken, Task<IReadOnlyList<Guid>>> due,
        Func<SvcScheduledJobs, Guid, CancellationToken, Task> handle,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<Guid> ids;
        using (var scope = scopes.CreateScope())
        {
            ids = await due(scope.ServiceProvider.GetRequiredService<SvcScheduledJobs>(), cancellationToken);
        }

        foreach (var id in ids)
        {
            try
            {
                using var scope = scopes.CreateScope();
                await handle(scope.ServiceProvider.GetRequiredService<SvcScheduledJobs>(), id, cancellationToken);
                await scope.ServiceProvider.GetRequiredService<UnitOfWork>().CommitAsync(cancellationToken);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                LogFailure(logger, job, e);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "Scheduled jobs skipped: another replica holds the lease")]
    private static partial void LogSkipped(ILogger logger);

    [LoggerMessage(Level = LogLevel.Error, Message = "Scheduled job {Job} failed")]
    private static partial void LogFailure(ILogger logger, string job, Exception exception);
}
