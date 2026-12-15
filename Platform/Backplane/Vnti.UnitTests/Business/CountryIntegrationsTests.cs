using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Vnti.Business.Common;
using Vnti.Core.Services.Providers;

namespace Vnti.UnitTests.Business;

/// <summary>ADR-032 A1: the deployment's country picks its own integration project; its adapters replace the defaults.</summary>
public sealed class CountryIntegrationsTests
{
    private static readonly IConfiguration Configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["Providers:SimulatorBaseUrl"] = "http://simulators.test/",
        ["Business:Payment:BaseUrl"] = "http://gateway.jm.test",
    }).Build();

    private static Func<IServiceProvider, DelegatingHandler> Monitor(string adapterId) => _ => new PassThrough();

    [Fact]
    public void The_countrys_project_replaces_the_default_adapter_and_others_are_ignored()
    {
        var services = new ServiceCollection();
        services.AddTransient<IPaymentProvider>(_ => new FakePayment("default"));

        var applied = CountryIntegrations.Apply([new Fake("TT", "tt-gateway"), new Fake("JM", "jm-gateway")], services, Configuration, "jm", CountryDeployment.Node, Monitor);

        Assert.True(applied);
        using var provider = services.BuildServiceProvider();
        var payment = Assert.IsType<FakePayment>(provider.GetRequiredService<IPaymentProvider>());
        Assert.Equal("jm-gateway", payment.Name);
        Assert.Equal(new Uri("http://gateway.jm.test/"), payment.BaseAddress);
    }

    [Fact]
    public void A_country_without_a_project_keeps_the_defaults()
    {
        var services = new ServiceCollection();
        services.AddTransient<IPaymentProvider>(_ => new FakePayment("default"));

        Assert.False(CountryIntegrations.Apply([new Fake("JM", "jm-gateway")], services, Configuration, "QA", CountryDeployment.Node, Monitor));
        using var provider = services.BuildServiceProvider();
        Assert.Equal("default", ((FakePayment)provider.GetRequiredService<IPaymentProvider>()).Name);
    }

    [Fact]
    public void Two_projects_for_one_country_are_refused()
    {
        Assert.Throws<InvalidOperationException>(() => CountryIntegrations.Apply([new Fake("JM", "a"), new Fake("JM", "b")], new ServiceCollection(), Configuration, "JM", CountryDeployment.Node, Monitor));
    }

    private sealed class Fake(string country, string name) : ICountryIntegrations
    {
        public string Country => country;

        public void Register(CountryIntegrationBuilder builder) =>
            builder.AddHttpAdapter<IPaymentProvider>("payment", builder.BaseUrlOf("Payment"), (http, _) => new FakePayment(name, http.BaseAddress));
    }

    private sealed class FakePayment(string name, Uri? baseAddress = null) : IPaymentProvider
    {
        public string Name => name;

        public Uri? BaseAddress => baseAddress;

        public Task<Checkout> CreateCheckoutAsync(CheckoutRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<string> RefundAsync(RefundRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<ProviderPaymentRecord>> SettlementAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class PassThrough : DelegatingHandler;
}
