using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Vnti.Application.Audit;
using Vnti.Infrastructure.Security.Tokens;
using Vnti.Node.Api;

namespace Vnti.IntegrationTests.Isolation;

/// <summary>A National Node host for one synthetic country, with its own database, issuer and keys.</summary>
public sealed class NodeHost(string country, string connectionString) : WebApplicationFactory<NodeApiEntryPoint>
{
    public string Country { get; } = country;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("Deployment:Issuer", $"https://node-{Country.ToLowerInvariant()}.vnti.test");
        builder.UseSetting("Deployment:Audience", $"vnti-node-{Country.ToLowerInvariant()}");
        builder.UseSetting("Deployment:CountryCode", Country);
        builder.UseSetting("ConnectionStrings:Node", connectionString);
    }

    public string IssueToken(string subject, string? country, params string[] permissions) =>
        Services.GetRequiredService<AccessTokenService>().Issue(subject, country, "officer", permissions);

    public IAuditChainVerifier AuditVerifier => Services.GetRequiredService<IAuditChainVerifier>();
}
