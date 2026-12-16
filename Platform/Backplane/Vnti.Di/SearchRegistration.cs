using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using NHibernate;
using Vnti.Core.Domain.Enums;
using Vnti.Infra.EventHandlers;
using Vnti.Infra.Messaging;
using Vnti.Infra.NHibernate;
using Vnti.Infra.Services.Search;
using Vnti.Infra.Services.Search.Strategies;
using Vnti.Infra.Settings;

namespace Vnti.Di;

/// <summary>
/// OpenSearch sync (ADR-045), as AMAN's ElasticSearch sync: off unless OpenSearch:IsEnabled. When on, the session
/// factories of the stores that hold searchable entities record changes and queue one local outbox message per change
/// at commit; the handler re-reads the entity and writes the country's own index. PostgreSQL stays the source of truth.
/// </summary>
public static class SearchRegistration
{
    public static OpenSearchSettings ReadOpenSearch(IConfiguration configuration) =>
        configuration.GetSection(OpenSearchSettings.Section).Get<OpenSearchSettings>() ?? new OpenSearchSettings();

    public static IServiceCollection AddVntiSearch(this IServiceCollection services, IConfiguration configuration, StoreKind primaryStore, string countryCode)
    {
        var settings = ReadOpenSearch(configuration);
        services.AddSingleton(settings);
        services.AddSingleton(sp => new SvcSearchIndex(settings, countryCode, sp.GetRequiredService<ILogger<SvcSearchIndex>>()));
        if (primaryStore == StoreKind.Node)
        {
            services.AddSingleton<ISearchSyncStrategy, CaseSearchStrategy>();
            services.AddSingleton<ISearchSyncStrategy, AuthorisationSearchStrategy>();
        }
        else
        {
            services.AddSingleton<ISearchSyncStrategy, ProfileSearchStrategy>();
        }

        services.AddSingleton<SearchSyncStrategyResolver>();
        services.AddSingleton<SvcSearchSeeder>();

        // Profiles live in the vault, cases in the node store: each handler runs in its own store's transaction.
        var store = primaryStore == StoreKind.Node ? StoreKind.Node : StoreKind.Vault;
        services.AddScoped<IMessageHandler>(sp => new SearchSyncHandler(
            store,
            Vnti.Api.Common.Federation.MessageDispatcher.UnitOfWorkFor(sp, store),
            sp.GetRequiredService<SvcSearchIndex>(),
            sp.GetRequiredService<SearchSyncStrategyResolver>()));

        if (settings.IsEnabled)
        {
            services.AddHealthChecks().AddCheck<OpenSearchHealthCheck>("opensearch", HealthStatus.Degraded, ["ready"]);
        }

        return services;
    }

    /// <summary>The store whose session factory records search changes on this deployment.</summary>
    public static bool SyncsStore(OpenSearchSettings settings, StoreKind primaryStore, StoreKind store) =>
        settings.IsEnabled && (primaryStore == StoreKind.Node ? store == StoreKind.Node : store == StoreKind.Vault);
}

/// <summary>Degraded, not unhealthy, when OpenSearch is down: search waits, case work goes on (outbox retries).</summary>
internal sealed class OpenSearchHealthCheck(SvcSearchIndex index) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) =>
        await index.PingAsync(cancellationToken) ? HealthCheckResult.Healthy() : HealthCheckResult.Degraded("OpenSearch unreachable");
}
