using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Vnti.Infra.NHibernate;
using Vnti.Infra.Services.Catalogue;

namespace Vnti.Api.Common.Operator;

/// <summary>
/// ADR-073: pulls the operator's published shared content every five minutes and keeps it when its signature verifies
/// against the pinned operator content key. While the operator is unreachable the last good copy stays in use.
/// </summary>
public sealed partial class SharedContentSync(IServiceScopeFactory scopes, IHttpClientFactory clients, OperatorContentSource source, TimeProvider timeProvider, ILogger<SharedContentSync> logger) : BackgroundService
{
    public const string Client = "operator-content";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await SyncOnceAsync(stoppingToken);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                LogFailed(logger, e);
            }

            await Task.Delay(TimeSpan.FromMinutes(5), timeProvider, stoppingToken);
        }
    }

    public async Task<int?> SyncOnceAsync(CancellationToken cancellationToken)
    {
        if (!source.Configured)
        {
            return null;
        }

        using var response = await clients.CreateClient(Client).GetAsync(new Uri(source.BaseUrl!, "operator/v1/content"), cancellationToken);
        if (response.StatusCode == System.Net.HttpStatusCode.NoContent || !response.IsSuccessStatusCode)
        {
            return null;
        }

        var bundle = await response.Content.ReadAsStringAsync(cancellationToken);
        using var scope = scopes.CreateScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<UnitOfWork>();
        var version = await scope.ServiceProvider.GetRequiredService<SvcSharedContentCopy>().AcceptAsync(bundle, cancellationToken);
        if (version is null)
        {
            LogRefused(logger);
            return null;
        }

        await unitOfWork.CommitAsync(cancellationToken);
        return version;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Fetching the shared content from the operator failed; the last good copy stays in use.")]
    private static partial void LogFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The operator's shared content was refused: its signature does not verify against the pinned key, or it is not valid.")]
    private static partial void LogRefused(ILogger logger);
}
