using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Vnti.Api.Common;

namespace Vnti.ArchitectureTests;

/// <summary>
/// Every endpoint declares a required permission or is explicitly anonymous (adapted from the AMAN
/// authorisation coverage scan pattern). Node API endpoints must sit under the country route group.
/// No database is touched: session factories are created lazily.
/// </summary>
public sealed class EndpointGuardCoverageTests
{
    private sealed class Host<TEntryPoint>(bool node) : WebApplicationFactory<TEntryPoint>
        where TEntryPoint : class
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("Deployment:Issuer", "https://arch-test");
            builder.UseSetting("Deployment:Audience", "arch-test");
            builder.UseSetting("Deployment:CountryCode", "JM");
            builder.UseSetting("Deployment:Role", node ? "Node" : "Home");
            builder.UseSetting("Home:NationalityCode", "JAM");
            builder.UseSetting(node ? "ConnectionStrings:Node" : "ConnectionStrings:Home", "Host=unused");
            builder.UseSetting("ConnectionStrings:Vault", "Host=unused");
            builder.UseSetting("Federation:RelayEnabled", "false");
        }
    }

    private static List<RouteEndpoint> Endpoints<T>(WebApplicationFactory<T> host)
        where T : class =>
        host.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>().ToList();

    private static void AssertGuarded(IEnumerable<RouteEndpoint> endpoints)
    {
        var unguarded = endpoints
            .Where(e => e.Metadata.GetMetadata<RequiredPermissionAttribute>() is null && e.Metadata.GetMetadata<IAllowAnonymous>() is null)
            .Select(e => e.RoutePattern.RawText)
            .ToList();
        Assert.Empty(unguarded);
    }

    [Fact]
    public void Node_endpoints_are_guarded_and_country_scoped()
    {
        using var host = new Host<Vnti.Api.Main.MainApiEntryPoint>(node: true);
        var endpoints = Endpoints(host);
        Assert.NotEmpty(endpoints);
        AssertGuarded(endpoints);

        var apiOutsideCountryGroup = endpoints
            .Select(e => e.RoutePattern.RawText ?? string.Empty)
            .Where(p => p.StartsWith("/api/", StringComparison.Ordinal) && !p.StartsWith("/api/countries/{countryCode}/", StringComparison.Ordinal))
            .ToList();
        Assert.Empty(apiOutsideCountryGroup);
    }

    [Fact]
    public void Home_endpoints_are_guarded()
    {
        using var host = new Host<Vnti.Api.Main.MainApiEntryPoint>(node: false);
        var endpoints = Endpoints(host);
        Assert.NotEmpty(endpoints);
        AssertGuarded(endpoints);
    }

    // Routes only Integration may serve (ADR-044): peers and outside systems call these and nothing else.
    private static readonly string[] IntegrationOnly =
        ["/federation/", "/payments/v1/", "/national/v1/", "/movement/v1/", "/identity/v1/", "/integration/v1/", "/verification/v1/"];

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Integration_is_the_only_door_and_serves_no_people(bool node)
    {
        using var integration = new Host<Vnti.Api.Integration.IntegrationApiEntryPoint>(node);
        var integrationRoutes = Endpoints(integration).Select(e => e.RoutePattern.RawText ?? string.Empty).ToList();
        AssertGuarded(Endpoints(integration));
        Assert.Contains("/federation/v1/messages", integrationRoutes);
        Assert.DoesNotContain(integrationRoutes, r => r.StartsWith("/api/", StringComparison.Ordinal) || r.StartsWith("/auth/", StringComparison.Ordinal) || r.StartsWith("/wallet/", StringComparison.Ordinal));

        using var main = new Host<Vnti.Api.Main.MainApiEntryPoint>(node);
        var mainRoutes = Endpoints(main).Select(e => e.RoutePattern.RawText ?? string.Empty).ToList();
        Assert.DoesNotContain(mainRoutes, r => IntegrationOnly.Any(prefix => r.StartsWith(prefix, StringComparison.Ordinal)));
    }
}
