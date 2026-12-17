using System.Reflection;
using Vnti.Core.Services.Messaging;
using Vnti.Core.Services.Security;

namespace Vnti.UnitTests.Messaging;

/// <summary>ADR-047: every message type either needs a permission from another country or never crosses a border.</summary>
public sealed class ExchangeRulesTests
{
    private static List<string> Constants(Type type) =>
        [.. type.GetFields(BindingFlags.Public | BindingFlags.Static).Where(f => f is { IsLiteral: true }).Select(f => (string)f.GetRawConstantValue()!)];

    [Fact]
    public void Every_message_type_is_decided_exactly_once()
    {
        foreach (var type in Constants(typeof(MessageTypes)))
        {
            Assert.True(ExchangeRules.PermissionFor(type) is not null ^ ExchangeRules.InsideOneCountry.Contains(type), $"{type}: add it to ExchangeRules, with the permission another country needs or as a type that stays inside one country");
        }
    }

    [Fact]
    public void Every_exchange_permission_covers_a_message_and_can_be_granted_to_countries_only()
    {
        var used = Constants(typeof(MessageTypes)).Select(ExchangeRules.PermissionFor).OfType<string>().ToHashSet(StringComparer.Ordinal);
        var assignable = PermissionCatalogue.ClientModules(memberCountry: true).SelectMany(m => m.Permissions).Select(p => p.Code).ToHashSet(StringComparer.Ordinal);
        Assert.Equal(used.Order(StringComparer.Ordinal), assignable.Order(StringComparer.Ordinal));
        Assert.All(assignable, code =>
        {
            Assert.True(PermissionCatalogue.CountryAssignable(code));
            Assert.False(PermissionCatalogue.IntegrationAssignable(code));
        });
    }

    [Fact]
    public void No_staff_role_can_hold_an_exchange_permission_and_no_country_can_hold_case_access()
    {
        var staff = PermissionCatalogue.Modules(platform: false).Concat(PermissionCatalogue.Modules(platform: true)).SelectMany(m => m.Permissions).Select(p => p.Code);
        Assert.DoesNotContain(staff, code => code.StartsWith("exchange.", StringComparison.Ordinal));
        Assert.False(PermissionCatalogue.CountryAssignable(Permissions.ApplicationsRead));
        Assert.False(PermissionCatalogue.CountryAssignable(Permissions.ReportsRead));
    }
}
