using System.Reflection;
using System.Text.RegularExpressions;

namespace Vnti.ArchitectureTests;

/// <summary>module-boundaries.md section 3 and aman-vnti-boundary.md B2, enforced by reflection without a library.</summary>
public sealed partial class DependencyRuleTests
{
    private static readonly Assembly Core = typeof(Vnti.Core.Domain.Shared.CountryCode).Assembly;
    private static readonly Assembly Infra = typeof(Vnti.Infra.Persistence.SqlMigrator).Assembly;
    private static readonly Assembly ApiCommon = typeof(Vnti.Api.Common.ApiEndpointExtensions).Assembly;
    private static readonly Assembly WorkflowApi = typeof(Vnti.Api.Workflow.WorkflowEndpoints).Assembly;
    private static readonly Assembly Federation = typeof(Vnti.Federation.EnvelopeSigner).Assembly;
    private static readonly Assembly Credentials = typeof(Vnti.Credentials.SdJwt).Assembly;
    private static readonly Assembly WalletCore = typeof(Vnti.Wallet.Core.WalletClient).Assembly;

    private static readonly string[] InfrastructurePackages = ["NHibernate", "Npgsql", "Microsoft.AspNetCore", "Confluent.Kafka", "StackExchange.Redis", "Microsoft.IdentityModel"];

    private static string[] References(Assembly assembly) =>
        assembly.GetReferencedAssemblies().Select(a => a.Name!).ToArray();

    [Fact]
    public void Core_references_no_vnti_project_and_no_infrastructure_package()
    {
        var references = References(Core);
        Assert.DoesNotContain(references, r => r.StartsWith("Vnti.", StringComparison.Ordinal));
        Assert.DoesNotContain(references, r => InfrastructurePackages.Any(p => r.StartsWith(p, StringComparison.Ordinal)));
    }

    [Fact]
    public void Infra_references_only_core_and_the_credential_formats_and_no_web_framework()
    {
        // Vnti.Credentials is a protocol library with no VNTI dependency (ADR-026), like Vnti.Federation.
        var references = References(Infra);
        Assert.Equal(["Vnti.Core", "Vnti.Credentials"], references.Where(r => r.StartsWith("Vnti.", StringComparison.Ordinal)).Order(StringComparer.Ordinal));
        Assert.DoesNotContain(references, r => r.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal));
    }

    [Fact]
    public void Shared_api_plumbing_does_not_reference_hosts()
    {
        Assert.DoesNotContain(References(ApiCommon), r => r.StartsWith("Vnti.Api.Home", StringComparison.Ordinal) || r.StartsWith("Vnti.Api.Node", StringComparison.Ordinal));
    }

    [Fact]
    public void Workflow_endpoints_reference_shared_plumbing_and_no_host()
    {
        // ADR-024 amendment: the workflow routes are their own project but run inside the node host.
        var references = References(WorkflowApi);
        Assert.Contains("Vnti.Api.Common", references);
        Assert.DoesNotContain(references, r => r.StartsWith("Vnti.Api.Home", StringComparison.Ordinal) || r.StartsWith("Vnti.Api.Node", StringComparison.Ordinal) || r.StartsWith("Vnti.Di", StringComparison.Ordinal));
    }

    [Fact]
    public void Federation_protocol_library_has_no_vnti_dependency()
    {
        Assert.DoesNotContain(References(Federation), r => r.StartsWith("Vnti.", StringComparison.Ordinal));
    }

    [Fact]
    public void Credential_format_library_has_no_vnti_dependency()
    {
        Assert.DoesNotContain(References(Credentials), r => r.StartsWith("Vnti.", StringComparison.Ordinal));
    }

    [Fact]
    public void Wallet_core_depends_only_on_the_credential_formats()
    {
        // The mobile wallet talks to nodes over the public protocols only (ADR-026): no server project, no web framework.
        var references = References(WalletCore);
        Assert.Equal(["Vnti.Credentials"], references.Where(r => r.StartsWith("Vnti.", StringComparison.Ordinal)));
        Assert.DoesNotContain(references, r => r.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal) || r.StartsWith("NHibernate", StringComparison.Ordinal));
    }

    [Fact]
    public void Country_integration_projects_see_only_the_ports_and_never_another_country()
    {
        // ADR-032 A1: Platform/Business/Vnti.Business.<CC> implements Vnti.Core ports for one country. It may use the
        // shared adapter plumbing (Business.Common, Infra) but no host, federation or composition code, and no other country.
        Assembly[] countries = [.. Vnti.Di.DependencyRegister.CountryProjects.Select(p => p.GetType().Assembly)];
        Assert.Equal(8, countries.Length);
        foreach (var country in countries)
        {
            var references = References(country).Where(r => r.StartsWith("Vnti.", StringComparison.Ordinal)).ToList();
            Assert.All(references, r => Assert.Contains(r, (string[])["Vnti.Business.Common", "Vnti.Core", "Vnti.Infra", "Vnti.Credentials"]));
        }

        var common = References(typeof(Vnti.Business.Common.ICountryIntegrations).Assembly).Where(r => r.StartsWith("Vnti.", StringComparison.Ordinal));
        Assert.All(common, r => Assert.Contains(r, (string[])["Vnti.Core", "Vnti.Infra", "Vnti.Credentials"]));
    }

    [Fact]
    public void No_forbidden_assembly_is_shipped_or_referenced()
    {
        var forbidden = ForbiddenName();
        var shipped = Directory.GetFiles(AppContext.BaseDirectory, "*.dll").Select(Path.GetFileNameWithoutExtension);
        Assert.DoesNotContain(shipped, name => forbidden.IsMatch(name!));

        var loaded = AppDomain.CurrentDomain.GetAssemblies().SelectMany(a => a.GetReferencedAssemblies().Select(r => r.Name!));
        Assert.DoesNotContain(loaded, name => forbidden.IsMatch(name));
    }

    [Fact]
    public void No_project_or_props_file_mentions_a_forbidden_package()
    {
        var root = RepositoryRoot();
        var files = Directory.EnumerateFiles(root, "*.csproj", SearchOption.AllDirectories)
            .Concat(Directory.EnumerateFiles(root, "*.props", SearchOption.AllDirectories))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal));
        var include = IncludeAttribute();
        var offenders = files
            .SelectMany(f => include.Matches(File.ReadAllText(f)).Select(m => (File: f, Name: m.Groups[1].Value)))
            .Where(x => ForbiddenName().IsMatch(Path.GetFileNameWithoutExtension(x.Name)))
            .ToList();
        Assert.Empty(offenders);
    }

    [Fact]
    public void MassTransit_stays_on_the_open_source_line_and_in_the_messaging_plumbing()
    {
        // ADR-043: the Kafka rider (Ahmad's choice, as in AMAN). Version 9 is commercially licensed, and the bus is used
        // only as a transport behind the outbox, so domain and infrastructure code never see it.
        var props = File.ReadAllText(Path.Combine(RepositoryRoot(), "Directory.Packages.props"));
        var versions = MassTransitVersion().Matches(props).Select(m => int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)).ToList();
        Assert.NotEmpty(versions);
        Assert.All(versions, major => Assert.Equal(8, major));
        foreach (var assembly in new[] { Core, Infra, Federation, Credentials, WorkflowApi })
        {
            Assert.DoesNotContain(References(assembly), r => r.StartsWith("MassTransit", StringComparison.Ordinal));
        }
    }

    [GeneratedRegex(@"Include=""MassTransit[^""]*""\s+Version=""(\d+)\.")]
    private static partial Regex MassTransitVersion();

    internal static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Vnti.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Vnti.slnx not found above the test output.");
    }

    [GeneratedRegex(@"^(Aman(\.|$)|MediatR|Microsoft\.EntityFrameworkCore)", RegexOptions.IgnoreCase)]
    private static partial Regex ForbiddenName();

    [GeneratedRegex(@"Include=""([^""]+)""")]
    private static partial Regex IncludeAttribute();
}
