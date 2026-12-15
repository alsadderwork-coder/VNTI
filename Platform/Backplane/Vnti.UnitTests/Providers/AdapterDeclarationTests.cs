using Vnti.Core.Services.Providers;
using Vnti.Infra.Providers;

namespace Vnti.UnitTests.Providers;

public sealed class AdapterDeclarationTests
{
    [Fact]
    public void Every_pilot_declaration_is_complete() =>
        Assert.All(AdapterRegistry.PilotDefaults(), d => Assert.Empty(d.Validate()));

    [Fact]
    public void Every_provider_port_has_a_declaration()
    {
        var ids = AdapterRegistry.PilotDefaults().Select(d => d.Id).ToHashSet();
        string[] ports = [AdapterRegistry.Screening, AdapterRegistry.Sltd, AdapterRegistry.Kyc, AdapterRegistry.Financial,
            AdapterRegistry.Deduplication, AdapterRegistry.Notification, AdapterRegistry.Payment, AdapterRegistry.MovementFeeds];
        Assert.All(ports, p => Assert.Contains(p, ids));
        var portInterfaces = typeof(IScreeningProvider).Assembly.GetTypes()
            .Count(t => t.IsInterface && t.Namespace == typeof(IScreeningProvider).Namespace && t.Name.EndsWith("Provider", StringComparison.Ordinal));
        Assert.True(ids.Count - 1 >= portInterfaces, "a provider port was added without an adapter declaration");
    }

    [Fact]
    public void Every_category_is_declared_by_at_least_one_adapter()
    {
        var declared = AdapterRegistry.PilotDefaults().SelectMany(d => d.Categories).ToHashSet();
        Assert.All(AdapterCategories.All, c => Assert.Contains(c, declared));
    }

    [Fact]
    public void A_deployment_sees_only_the_adapters_available_to_it()
    {
        var node = new AdapterRegistry([], "SAU");
        Assert.DoesNotContain(node.Declarations, d => d.Id == AdapterRegistry.Kyc);
        Assert.Contains(node.Declarations, d => d.Id == AdapterRegistry.Payment);
        Assert.Contains(new AdapterRegistry([], "hub").Declarations, d => d.Id == AdapterRegistry.Kyc);
    }

    [Fact]
    public void An_incomplete_declaration_stops_the_deployment()
    {
        var bad = AdapterRegistry.PilotDefaults()[0] with { DataCategories = [], TimeoutSeconds = 0 };
        Assert.Throws<InvalidOperationException>(() => new AdapterRegistry([bad], "hub"));
    }
}
