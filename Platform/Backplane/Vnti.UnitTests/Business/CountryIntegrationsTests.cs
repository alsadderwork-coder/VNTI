using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Vnti.Business.Api.Common;
using Vnti.Business.Api.Common.Adapters;
using Vnti.Core.Services.Providers;

namespace Vnti.UnitTests.Business;

/// <summary>ADR-032 A1, ADR-044: a Business host serves both of its country's deployments; the country's adapters replace the simulators per deployment.</summary>
public sealed class CountryIntegrationsTests
{
    private static readonly IConfiguration Configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["Providers:SimulatorBaseUrl"] = "http://simulators.test/",
        ["Business:Payment:BaseUrl"] = "http://gateway.jm.test",
    }).Build();

    [Fact]
    public void The_countrys_adapter_replaces_the_simulator_only_for_the_deployment_it_registers()
    {
        var services = new ServiceCollection();
        foreach (var deployment in new[] { CountryDeployment.Node, CountryDeployment.Home })
        {
            var builder = new CountryIntegrationBuilder(services, Configuration, "JM", deployment);
            DefaultAdapters.Register(builder);
            new Fake().Register(builder);
        }

        using var provider = services.BuildServiceProvider();
        var node = Assert.IsType<FakePayment>(provider.GetRequiredKeyedService<IPaymentProvider>("node"));
        Assert.Equal(new Uri("http://gateway.jm.test/"), node.BaseAddress);
        Assert.IsType<SimulatorPaymentProvider>(provider.GetRequiredKeyedService<IPaymentProvider>("home"));
        Assert.IsType<SimulatorScreeningProvider>(provider.GetRequiredKeyedService<IScreeningProvider>("node"));
        Assert.Null(provider.GetService<IPaymentProvider>());
    }

    [Fact]
    public void An_unconfigured_integration_points_at_the_simulators()
    {
        var builder = new CountryIntegrationBuilder(new ServiceCollection(), Configuration, "JM", CountryDeployment.Home);
        Assert.Equal("home", builder.DeploymentKey);
        Assert.Equal(new Uri("http://simulators.test/"), builder.BaseUrlOf("Kyc"));
        Assert.Equal(new Uri("http://gateway.jm.test/"), builder.BaseUrlOf("Payment"));
    }

    private sealed class Fake : ICountryIntegrations
    {
        public string Country => "JM";

        public void Register(CountryIntegrationBuilder builder)
        {
            if (builder.Deployment == CountryDeployment.Node)
            {
                builder.AddHttpAdapter<IPaymentProvider>("payment", builder.BaseUrlOf("Payment"), (http, _) => new FakePayment(http.BaseAddress));
            }
        }
    }

    private sealed class FakePayment(Uri? baseAddress) : IPaymentProvider
    {
        public Uri? BaseAddress => baseAddress;

        public Task<Checkout> CreateCheckoutAsync(CheckoutRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<string> RefundAsync(RefundRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<ProviderPaymentRecord>> SettlementAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
