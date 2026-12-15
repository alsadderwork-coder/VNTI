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
        using var host = new Host<Vnti.Api.Node.NodeApiEntryPoint>(node: true);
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
        using var host = new Host<Vnti.Api.Home.HomeApiEntryPoint>(node: false);
        var endpoints = Endpoints(host);
        Assert.NotEmpty(endpoints);
        AssertGuarded(endpoints);
    }
}
