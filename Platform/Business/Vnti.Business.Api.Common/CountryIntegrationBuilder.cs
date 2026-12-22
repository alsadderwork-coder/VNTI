using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Vnti.Business.Api.Common.Hosting;
using Vnti.Core.Services.Providers;

namespace Vnti.Business.Api.Common;

/// <summary>Which of the country's deployments is calling (ADR-031): its National Node or its traveller home service.</summary>
public enum CountryDeployment
{
    Node,
    Home,
}

/// <summary>
/// What a country project may register (ADR-032 A1, ADR-044). Each adapter is registered for one of the country's two
/// deployments; the Business host serves both and picks by the caller's "vnti-deployment" metadata. Every HTTP adapter
/// reports how the outside system answered, so the calling deployment can record integration health (FR-INT-007).
/// </summary>
public sealed class CountryIntegrationBuilder(IServiceCollection services, IConfiguration configuration, string country, CountryDeployment deployment)
{
    public IServiceCollection Services => services;

    public string Country => country;

    public CountryDeployment Deployment => deployment;

    /// <summary>The key the ports of this deployment are registered under: "node" or "home".</summary>
    public string DeploymentKey => KeyOf(deployment);

    /// <summary>The country project's own settings: the "Business" configuration section (secrets come from the secret store, not the repository).</summary>
    public IConfigurationSection Settings => configuration.GetSection("Business");

    /// <summary>The simulators' address: the default for every integration a country has not contracted yet.</summary>
    public Uri SimulatorBaseUrl => new(configuration["Providers:SimulatorBaseUrl"] ?? "http://localhost:5300/");

    /// <summary>The address configured at Business:&lt;key&gt;:BaseUrl, or the simulators.</summary>
    public Uri BaseUrlOf(string key) => Settings[$"{key}:BaseUrl"] is { Length: > 0 } url ? new Uri(url.EndsWith('/') ? url : url + "/") : SimulatorBaseUrl;

    /// <summary>The header that tells the simulators which country is calling. Sent to the simulators only.</summary>
    public const string SimulatorCountryHeader = "X-Vnti-Country";

    public static string KeyOf(CountryDeployment deployment) => deployment == CountryDeployment.Node ? "node" : "home";

    /// <summary>Registers an HTTP adapter for a port of this deployment, replacing the default. <paramref name="adapterId"/> is its id (<see cref="AdapterIds"/>).</summary>
    public CountryIntegrationBuilder AddHttpAdapter<TPort>(string adapterId, Uri baseAddress, Func<HttpClient, IServiceProvider, TPort> create)
        where TPort : class
    {
        ArgumentNullException.ThrowIfNull(create);
        var name = AddClient(adapterId, baseAddress);
        services.AddKeyedTransient(DeploymentKey, (sp, _) => create(sp.GetRequiredService<IHttpClientFactory>().CreateClient(name), sp));
        return this;
    }

    /// <summary>
    /// Puts an adapter in front of the one registered so far for a port of this deployment (ADR-075). It gets that
    /// adapter and, when <paramref name="baseAddress"/> is set, its own HTTP client with the same call reporting.
    /// </summary>
    public CountryIntegrationBuilder DecorateHttpAdapter<TPort>(string adapterId, Uri? baseAddress, Func<TPort, HttpClient?, IServiceProvider, TPort> create)
        where TPort : class
    {
        ArgumentNullException.ThrowIfNull(create);
        var inner = services.LastOrDefault(d => d.ServiceType == typeof(TPort) && Equals(d.ServiceKey, DeploymentKey))?.KeyedImplementationFactory
            ?? throw new InvalidOperationException($"No {typeof(TPort).Name} adapter is registered for {DeploymentKey}.");
        var name = baseAddress is null ? null : AddClient(adapterId, baseAddress);
        services.AddKeyedTransient(DeploymentKey, (sp, key) => create((TPort)inner(sp, key), name is null ? null : sp.GetRequiredService<IHttpClientFactory>().CreateClient(name), sp));
        return this;
    }

    private string AddClient(string adapterId, Uri baseAddress)
    {
        var name = $"business-{country}-{DeploymentKey}-{adapterId}";
        services.AddHttpClient(name, client =>
        {
            client.BaseAddress = baseAddress;
            // The caller's deadline (its adapter timeout setting) cancels the call first; this is only the outer limit.
            client.Timeout = TimeSpan.FromSeconds(AdapterDeclaration.MaxTimeoutSeconds + 5);
            // Only the simulators are told which country asks (per-country watchlists and switches); a real system is not.
            // A country adapter replacing a default configures the same named client again, after it: the last one decides.
            client.DefaultRequestHeaders.Remove(SimulatorCountryHeader);
            if (baseAddress == SimulatorBaseUrl)
            {
                client.DefaultRequestHeaders.Add(SimulatorCountryHeader, country);
            }
        }).AddHttpMessageHandler(() => new ProviderCallObserver());
        return name;
    }

    /// <summary>Registers a non-HTTP adapter (an SDK client, a queue) for a port of this deployment, replacing the default.</summary>
    public CountryIntegrationBuilder AddAdapter<TPort>(Func<IServiceProvider, TPort> create)
        where TPort : class
    {
        ArgumentNullException.ThrowIfNull(create);
        services.AddKeyedTransient(DeploymentKey, (sp, _) => create(sp));
        return this;
    }
}
