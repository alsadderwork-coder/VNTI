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

    /// <summary>ADR-073: the operator service, outside every country deployment.</summary>
    private sealed class OperatorHost : WebApplicationFactory<Vnti.Api.Operator.OperatorApiEntryPoint>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:Operator", "Host=unused");
            builder.UseSetting("Operator:ForwardEvents", "false");
        }
    }

    private static List<RouteEndpoint> Endpoints<T>(WebApplicationFactory<T> host)
        where T : class =>
        host.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>().ToList();

    // MVC attribute routes have no leading slash ("api/..."), minimal API routes do ("/health").
    private static string Route(RouteEndpoint endpoint) => "/" + (endpoint.RoutePattern.RawText ?? string.Empty).TrimStart('/');

    private static void AssertGuarded(IEnumerable<RouteEndpoint> endpoints)
    {
        var unguarded = endpoints
            .Where(e => e.Metadata.GetMetadata<RequiredPermissionAttribute>() is null && e.Metadata.GetMetadata<IAllowAnonymous>() is null)
            .Select(Route)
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
            .Select(Route)
            .Where(p => p.StartsWith("/api/", StringComparison.Ordinal) && !p.StartsWith("/api/countries/{countryCode}/", StringComparison.Ordinal))
            .ToList();
        Assert.Empty(apiOutsideCountryGroup);

        // ADR-095: every address that names an application asks which kinds of cases the person may see.
        var unscoped = endpoints
            .Where(e => Route(e).Contains(Vnti.Api.Common.Filters.CaseScopedAttribute.Address, StringComparison.OrdinalIgnoreCase))
            .Where(e => e.Metadata.GetMetadata<Microsoft.AspNetCore.Mvc.Controllers.ControllerActionDescriptor>()?.ControllerTypeInfo.IsDefined(typeof(Vnti.Api.Common.Filters.CaseScopedAttribute), inherit: true) != true)
            .Select(Route)
            .ToList();
        Assert.Empty(unscoped);
    }

    [Fact]
    public void Home_endpoints_are_guarded()
    {
        using var host = new Host<Vnti.Api.Main.MainApiEntryPoint>(node: false);
        var endpoints = Endpoints(host);
        Assert.NotEmpty(endpoints);
        AssertGuarded(endpoints);
    }

    [Fact]
    public void Operator_endpoints_are_guarded_and_serve_no_country_routes()
    {
        using var host = new OperatorHost();
        var endpoints = Endpoints(host);
        Assert.NotEmpty(endpoints);
        AssertGuarded(endpoints);
        Assert.DoesNotContain(endpoints.Select(Route), r => r.StartsWith("/api/", StringComparison.Ordinal) || r.StartsWith("/federation/", StringComparison.Ordinal));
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
        var integrationRoutes = Endpoints(integration).Select(Route).ToList();
        AssertGuarded(Endpoints(integration));
        Assert.Contains("/federation/v1/messages", integrationRoutes);
        Assert.DoesNotContain(integrationRoutes, r => r.StartsWith("/api/", StringComparison.Ordinal) || r.StartsWith("/auth/", StringComparison.Ordinal) || r.StartsWith("/wallet/", StringComparison.Ordinal));

        using var main = new Host<Vnti.Api.Main.MainApiEntryPoint>(node);
        var mainRoutes = Endpoints(main).Select(Route).ToList();
        Assert.DoesNotContain(mainRoutes, r => IntegrationOnly.Any(prefix => r.StartsWith(prefix, StringComparison.Ordinal)));
    }

    /// <summary>
    /// The route table of every process and deployment kind: verb, route, permission or anonymous, transaction and
    /// rate limit. A change to it must be deliberate (ADR-045 moved the routes to controllers without changing them).
    /// Set VNTI_UPDATE_ROUTE_SNAPSHOT=1 to rewrite the snapshot after an intended change.
    /// </summary>
    [Fact]
    public void Route_table_matches_the_snapshot()
    {
        var lines = new List<string>();
        foreach (var node in new[] { false, true })
        {
            var kind = node ? "node" : "home";
            using (var main = new Host<Vnti.Api.Main.MainApiEntryPoint>(node))
            {
                lines.AddRange(Endpoints(main).Select(e => Describe("main", kind, e)));
            }

            using var integration = new Host<Vnti.Api.Integration.IntegrationApiEntryPoint>(node);
            lines.AddRange(Endpoints(integration).Select(e => Describe("integration", kind, e)));
        }

        using (var operatorHost = new OperatorHost())
        {
            lines.AddRange(Endpoints(operatorHost).Select(e => Describe("operator", "operator", e)));
        }

        lines.Sort(StringComparer.Ordinal);
        var actual = string.Join('\n', lines) + "\n";
        var path = Path.Combine(SnapshotFolder(), "routes.txt");
        if (Environment.GetEnvironmentVariable("VNTI_UPDATE_ROUTE_SNAPSHOT") == "1")
        {
            File.WriteAllText(path, actual);
        }

        Assert.Equal(File.ReadAllText(path), actual);
    }

    private static string Describe(string process, string kind, RouteEndpoint endpoint)
    {
        var verbs = endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods is { Count: > 0 } m ? string.Join(',', m) : "ANY";
        var guard = endpoint.Metadata.GetMetadata<RequiredPermissionAttribute>()?.Permission
            ?? (endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null ? "anonymous" : "UNGUARDED");
        var country = endpoint.Metadata.GetMetadata<Vnti.Api.Common.Filters.CountryScopedAttribute>() is not null || Route(endpoint).StartsWith("/api/countries/", StringComparison.Ordinal) ? " country" : string.Empty;
        var limit = endpoint.Metadata.GetMetadata<Microsoft.AspNetCore.RateLimiting.EnableRateLimitingAttribute>()?.PolicyName is { } p ? $" limit:{p}" : string.Empty;
        return $"{process} {kind} {verbs} {Route(endpoint)} {guard}{country}{limit}";
    }

    private static string SnapshotFolder([System.Runtime.CompilerServices.CallerFilePath] string path = "") =>
        Path.Combine(Path.GetDirectoryName(path)!, "Snapshots");
}
