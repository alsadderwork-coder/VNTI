using System.Reflection;
using System.Text.RegularExpressions;

namespace Vnti.ArchitectureTests;

/// <summary>module-boundaries.md section 3 and aman-vnti-boundary.md B2, enforced by reflection without a library.</summary>
public sealed partial class DependencyRuleTests
{
    private static readonly Assembly Core = typeof(Vnti.Core.Domain.Common.CountryCode).Assembly;
    private static readonly Assembly Infra = typeof(Vnti.Infra.NHibernate.SqlMigrator).Assembly;
    private static readonly Assembly ApiCommon = typeof(Vnti.Api.Common.ApiEndpointExtensions).Assembly;
    private static readonly Assembly WorkflowApi = typeof(Vnti.Api.Workflow.Controllers.WorkflowController).Assembly;
    private static readonly Assembly Contracts = typeof(Vnti.Contracts.Federation.EnvelopeSigner).Assembly;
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
        // Vnti.Contracts holds the wire formats (federation protocol, credential formats) with no VNTI dependency (ADR-044).
        var references = References(Infra);
        // ADR-063: Vnti.Mrtd (Doc 9303 chip protocols, no dependency) is shared by the phone and the home service's terminal.
        Assert.Equal(["Vnti.Contracts", "Vnti.Core", "Vnti.Mrtd"], references.Where(r => r.StartsWith("Vnti.", StringComparison.Ordinal)).Order(StringComparer.Ordinal));
        Assert.DoesNotContain(references, r => r.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal));
    }

    [Fact]
    public void Shared_api_plumbing_does_not_reference_hosts()
    {
        Assert.DoesNotContain(References(ApiCommon), r => r.StartsWith("Vnti.Api.Main", StringComparison.Ordinal) || r.StartsWith("Vnti.Api.Integration", StringComparison.Ordinal));
    }

    [Fact]
    public void Workflow_endpoints_reference_shared_plumbing_and_no_host()
    {
        // ADR-024 amendment: the workflow routes are their own project but run inside the node host.
        var references = References(WorkflowApi);
        Assert.Contains("Vnti.Api.Common", references);
        Assert.DoesNotContain(references, r => r.StartsWith("Vnti.Api.Main", StringComparison.Ordinal) || r.StartsWith("Vnti.Api.Integration", StringComparison.Ordinal) || r.StartsWith("Vnti.Di", StringComparison.Ordinal));
    }

    [Fact]
    public void Contracts_library_has_no_vnti_dependency()
    {
        // Federation protocol and credential formats are shared by every country and the app: no server code in them.
        Assert.DoesNotContain(References(Contracts), r => r.StartsWith("Vnti.", StringComparison.Ordinal));
    }

    [Fact]
    public void Wallet_core_depends_only_on_the_credential_formats()
    {
        // The mobile wallet talks to nodes over the public protocols only (ADR-026): no server project, no web framework.
        var references = References(WalletCore);
        Assert.Equal(["Vnti.Contracts"], references.Where(r => r.StartsWith("Vnti.", StringComparison.Ordinal)));
        Assert.DoesNotContain(references, r => r.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal) || r.StartsWith("NHibernate", StringComparison.Ordinal));
    }

    [Fact]
    public void Country_business_hosts_see_only_the_ports_and_never_another_country()
    {
        // ADR-044: Platform/Business/Vnti.Business.<Country> is one country's gRPC host of adapters to outside systems. It
        // uses the shared host plumbing only: no database, no case logic, no federation, no other country. The API
        // processes reach it over gRPC and never reference it.
        var business = Path.Combine(RepositoryRoot(), "Platform", "Business");
        var hosts = Directory.GetDirectories(business, "Vnti.Business.*").Where(d => !d.EndsWith("Vnti.Business.Api.Common", StringComparison.Ordinal)).ToList();
        Assert.Equal(19, hosts.Count); // eight Caribbean countries, Jordan (ADR-050) and ten African countries (18 Dec 2026)
        foreach (var host in hosts)
        {
            var name = Path.GetFileName(host);
            Assert.DoesNotMatch("\\.[A-Z]{2}$", name); // named by country, as in AMAN (Vnti.Business.Jamaica), not by code
            Assert.Equal(["Vnti.Business.Api.Common"], ProjectReferences(Path.Combine(host, name + ".csproj")));
        }

        Assert.Equal(["Vnti.Contracts", "Vnti.Core"], ProjectReferences(Path.Combine(business, "Vnti.Business.Api.Common", "Vnti.Business.Api.Common.csproj")).Order());
        foreach (var api in new[] { "Vnti.Di", "Vnti.Api.Main", "Vnti.Api.Integration", "Vnti.Infra" })
        {
            Assert.DoesNotContain(ProjectReferences(Path.Combine(RepositoryRoot(), "Platform", "Backplane", api, api + ".csproj")), r => r.StartsWith("Vnti.Business", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void Main_and_integration_hosts_do_not_reference_each_other()
    {
        Assert.DoesNotContain(References(typeof(Vnti.Api.Main.MainApiEntryPoint).Assembly), r => r == "Vnti.Api.Integration");
        Assert.DoesNotContain(References(typeof(Vnti.Api.Integration.IntegrationApiEntryPoint).Assembly), r => r == "Vnti.Api.Main");
    }

    private static List<string> ProjectReferences(string csproj) =>
        System.Xml.Linq.XDocument.Load(csproj).Descendants("ProjectReference")
            .Select(r => Path.GetFileNameWithoutExtension(r.Attribute("Include")!.Value.Replace('\\', '/')))
            .ToList();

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
        foreach (var assembly in new[] { Core, Infra, Contracts, WorkflowApi })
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
