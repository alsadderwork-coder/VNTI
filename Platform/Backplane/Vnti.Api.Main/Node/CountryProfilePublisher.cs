using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Assessments;
using Vnti.Infra.Services.Authorisations;
using Vnti.Infra.Services.Catalogue;
using Vnti.Infra.Services.Exchange;
using Vnti.Infra.Services.Movement;
using Vnti.Infra.Services.Notifications;
using Vnti.Infra.Services.Payments;
using Vnti.Infra.Services.Reporting;
using Vnti.Infra.Services.Scheduling;
using Vnti.Infra.Services.Trips;
using Vnti.Infra.Services.Wallet;
using Vnti.Infra.Settings;

namespace Vnti.Api.Main.Node;

/// <summary>
/// At start: publishes the country profile, so a configuration change reaches the home services with the next
/// deployment, and sends this country's grants to its own home service again (ADR-047), in case that one was restored.
/// Retried with back-off until it succeeds: on a busy machine the database or the outbox may not be ready yet, and a
/// country whose profile never reaches the home services is missing from the traveller's nationality list.
/// </summary>
public sealed partial class CountryProfilePublisher(IServiceScopeFactory scopes, ILogger<CountryProfilePublisher> logger, TimeProvider timeProvider) : IHostedService, IDisposable
{
    private static readonly TimeSpan FirstDelay = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan MaxDelay = TimeSpan.FromMinutes(2);
    private CancellationTokenSource? _stopping = new();
    private Task? _retries;

    /// <summary>The first attempt runs before the node serves, as before; only a failure moves on to background retries.</summary>
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!await TryPublishAsync(1, FirstDelay, cancellationToken))
        {
            _retries = RetryAsync(_stopping?.Token ?? new CancellationToken(canceled: true));
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        // A test host may dispose the services while it stops them. Whoever takes the source is the only one to use it.
        using var stopping = Interlocked.Exchange(ref _stopping, null);
        if (stopping is null)
        {
            return;
        }

        await stopping.CancelAsync();
        if (_retries is not null)
        {
            await _retries.WaitAsync(cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    public void Dispose() => Interlocked.Exchange(ref _stopping, null)?.Dispose();

    private async Task RetryAsync(CancellationToken stoppingToken)
    {
        var delay = FirstDelay;
        for (var attempt = 2; ; attempt++)
        {
            try
            {
                await Task.Delay(delay, timeProvider, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            delay = TimeSpan.FromTicks(Math.Min(delay.Ticks * 2, MaxDelay.Ticks));
            if (await TryPublishAsync(attempt, delay, stoppingToken))
            {
                LogPublishedAfterRetry(logger, attempt);
                return;
            }
        }
    }

    private async Task<bool> TryPublishAsync(int attempt, TimeSpan nextDelay, CancellationToken cancellationToken)
    {
        try
        {
            using var scope = scopes.CreateScope();
            var unitOfWork = scope.ServiceProvider.GetRequiredService<UnitOfWork>();
            await scope.ServiceProvider.GetRequiredService<Vnti.Infra.Services.Identity.SvcIntegrationClients>().ResendGrantsAsync(cancellationToken);
            await scope.ServiceProvider.GetRequiredService<SvcCountryProfile>().PublishAsync(cancellationToken);
            await unitOfWork.CommitAsync(cancellationToken);
            return true;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The node still serves meanwhile; an administrator can also republish from the officer portal.
            LogPublishFailed(logger, exception, attempt, nextDelay.TotalSeconds);
            return false;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Country profile could not be published at start (attempt {Attempt}); retrying in {DelaySeconds} s")]
    private static partial void LogPublishFailed(ILogger logger, Exception exception, int attempt, double delaySeconds);

    [LoggerMessage(Level = LogLevel.Information, Message = "Country profile published at start after {Attempt} attempts")]
    private static partial void LogPublishedAfterRetry(ILogger logger, int attempt);
}
