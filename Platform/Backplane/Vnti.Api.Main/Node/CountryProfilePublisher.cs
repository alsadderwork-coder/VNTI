using Vnti.Infra.Persistence;
using Vnti.Infra.Services.Node;

namespace Vnti.Api.Main.Node;

/// <summary>Publishes the country profile once at start, so a configuration change reaches the home service with the next deployment.</summary>
public sealed partial class CountryProfilePublisher(IServiceScopeFactory scopes, ILogger<CountryProfilePublisher> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var scope = scopes.CreateScope();
            var unitOfWork = scope.ServiceProvider.GetRequiredService<UnitOfWork>();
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
