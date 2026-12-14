using System.Reflection;
using System.Text.RegularExpressions;

namespace Vnti.ArchitectureTests;

/// <summary>module-boundaries.md section 3 and aman-vnti-boundary.md B2, enforced by reflection without a library.</summary>
public sealed partial class DependencyRuleTests
{
    private static readonly Assembly Domain = typeof(Vnti.Domain.Shared.CountryCode).Assembly;
    private static readonly Assembly Application = typeof(Vnti.Application.Security.CountryContext).Assembly;
    private static readonly Assembly Infrastructure = typeof(Vnti.Infrastructure.Persistence.SqlMigrator).Assembly;
    private static readonly Assembly Federation = typeof(Vnti.Federation.EnvelopeSigner).Assembly;

    private static readonly string[] InfrastructurePackages = ["NHibernate", "Npgsql", "Microsoft.AspNetCore", "Confluent.Kafka", "StackExchange.Redis", "Microsoft.IdentityModel"];

    private static string[] References(Assembly assembly) =>
        assembly.GetReferencedAssemblies().Select(a => a.Name!).ToArray();

    [Fact]
    public void Domain_references_no_vnti_project_and_no_infrastructure_package()
    {
        var references = References(Domain);
        Assert.DoesNotContain(references, r => r.StartsWith("Vnti.", StringComparison.Ordinal));
        Assert.DoesNotContain(references, r => InfrastructurePackages.Any(p => r.StartsWith(p, StringComparison.Ordinal)));
    }

    [Fact]
    public void Application_references_only_domain_and_no_infrastructure_package()
    {
        var references = References(Application);
        Assert.Equal(["Vnti.Domain"], references.Where(r => r.StartsWith("Vnti.", StringComparison.Ordinal)));
        Assert.DoesNotContain(references, r => InfrastructurePackages.Any(p => r.StartsWith(p, StringComparison.Ordinal)));
    }

    [Fact]
    public void Infrastructure_does_not_reference_hosts()
    {
        Assert.DoesNotContain(References(Infrastructure), r => r.StartsWith("Vnti.Hub", StringComparison.Ordinal) || r.StartsWith("Vnti.Node", StringComparison.Ordinal));
    }

    [Fact]
    public void Federation_protocol_library_has_no_vnti_dependency()
    {
        Assert.DoesNotContain(References(Federation), r => r.StartsWith("Vnti.", StringComparison.Ordinal));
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

    internal static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Vnti.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Vnti.slnx not found above the test output.");
    }

    [GeneratedRegex(@"^(Aman(\.|$)|MediatR|Microsoft\.EntityFrameworkCore|MassTransit)", RegexOptions.IgnoreCase)]
    private static partial Regex ForbiddenName();

    [GeneratedRegex(@"Include=""([^""]+)""")]
    private static partial Regex IncludeAttribute();
}
