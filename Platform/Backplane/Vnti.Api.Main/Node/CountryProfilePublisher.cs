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
/// Once at start: publishes the country profile, so a configuration change reaches the home services with the next
/// deployment, and sends this country's grants to its own home service again (ADR-047), in case that one was restored.
/// </summary>
public sealed partial class CountryProfilePublisher(IServiceScopeFactory scopes, ILogger<CountryProfilePublisher> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var scope = scopes.CreateScope();
            var unitOfWork = scope.ServiceProvider.GetRequiredService<UnitOfWork>();
            await scope.ServiceProvider.GetRequiredService<Vnti.Infra.Services.Identity.SvcIntegrationClients>().ResendGrantsAsync(cancellationToken);
            await scope.ServiceProvider.GetRequiredService<SvcCountryProfile>().PublishAsync(cancellationToken);
            await unitOfWork.CommitAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The node still serves; an administrator can republish from the officer portal.
            LogPublishFailed(logger, exception);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(Level = LogLevel.Warning, Message = "Country profile could not be published at start")]
    private static partial void LogPublishFailed(ILogger logger, Exception exception);
}
