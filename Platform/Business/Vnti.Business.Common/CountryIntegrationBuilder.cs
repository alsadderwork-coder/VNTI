using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Vnti.Core.Services.Providers;

namespace Vnti.Business.Common;

/// <summary>Which of the country's deployments is being composed (ADR-031): its National Node or its traveller home service.</summary>
public enum CountryDeployment
{
    Node,
    Home,
}

/// <summary>
/// What a country project may register (ADR-032 A1). Every HTTP adapter goes through the deployment's adapter
/// monitor, so its calls count for integration health and obey the timeout and settings in force (FR-INT-007,
/// FR-ADM-001), whichever country wrote it.
/// </summary>
public sealed class CountryIntegrationBuilder(
    IServiceCollection services,
    IConfiguration configuration,
    string country,
    CountryDeployment deployment,
    Func<string, Func<IServiceProvider, DelegatingHandler>> monitor)
{
    public IServiceCollection Services => services;

    public string Country => country;

    public CountryDeployment Deployment => deployment;

    /// <summary>The country project's own settings: the "Business" configuration section (secrets come from the secret store, not the repository).</summary>
    public IConfigurationSection Settings => configuration.GetSection("Business");

    /// <summary>The simulators' address: the default for every integration a country has not contracted yet.</summary>
    public Uri SimulatorBaseUrl => new(configuration["Providers:SimulatorBaseUrl"] ?? "http://localhost:5300/");

    /// <summary>The address configured at Business:&lt;key&gt;:BaseUrl, or the simulators.</summary>
    public Uri BaseUrlOf(string key) => Settings[$"{key}:BaseUrl"] is { Length: > 0 } url ? new Uri(url.EndsWith('/') ? url : url + "/") : SimulatorBaseUrl;

    /// <summary>Registers an HTTP adapter for a port, replacing the default. <paramref name="adapterId"/> is its id in the adapter registry.</summary>
    public CountryIntegrationBuilder AddHttpAdapter<TPort>(string adapterId, Uri baseAddress, Func<HttpClient, IServiceProvider, TPort> create)
        where TPort : class
    {
        ArgumentNullException.ThrowIfNull(create);
        var name = $"business-{country}-{adapterId}";
        services.AddHttpClient(name, client =>
        {
            client.BaseAddress = baseAddress;
            client.Timeout = TimeSpan.FromSeconds(AdapterDeclaration.MaxTimeoutSeconds + 5);
        }).AddHttpMessageHandler(monitor(adapterId));
        services.AddTransient(sp => create(sp.GetRequiredService<IHttpClientFactory>().CreateClient(name), sp));
        return this;
    }
}
