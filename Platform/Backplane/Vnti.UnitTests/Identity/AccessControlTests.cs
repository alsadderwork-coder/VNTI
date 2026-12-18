using System.Net;
using System.Reflection;
using Vnti.Core.Services.Security;
using Vnti.Infra.Services.Identity;
using Vnti.Infra.Services.Settings;

namespace Vnti.UnitTests.Identity;

/// <summary>ADR-039: the permission catalogue, integration client networks and country settings checks.</summary>
public sealed class AccessControlTests
{
    private static IEnumerable<string> PermissionConstants() =>
        typeof(Permissions).GetFields(BindingFlags.Public | BindingFlags.Static).Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue()!);

    [Fact]
    public void Every_permission_is_in_the_role_editor_catalogue_or_explicitly_not_assignable()
    {
        var catalogued = PermissionCatalogue.All.Select(p => p.Code).ToHashSet(StringComparer.Ordinal);
        Assert.All(PermissionConstants(), code => Assert.True(catalogued.Contains(code) || PermissionCatalogue.NotAssignable.Contains(code), $"{code} is missing from PermissionCatalogue"));
        Assert.All(PermissionCatalogue.All, p => Assert.False(string.IsNullOrWhiteSpace(p.Ar)));

        // Every permission a built-in role grants can be shown, so editing a seeded role loses nothing.
        foreach (var role in Roles.BuiltIn.Keys)
        {
            Assert.All(Roles.PermissionsOf(role), p => Assert.True(catalogued.Contains(p) || PermissionCatalogue.NotAssignable.Contains(p), $"{role}: {p}"));
        }
    }

    [Fact]
    public void Technical_admin_holds_every_country_staff_permission_and_nothing_else()
    {
        var others = new[] { Roles.Officer, Roles.Supervisor, Roles.CountryAdmin, Roles.ProfileReviewer, Roles.ProfileAdmin }.SelectMany(Roles.PermissionsOf).ToHashSet(StringComparer.Ordinal);
        Assert.Equal(others.Order(StringComparer.Ordinal), Roles.PermissionsOf(Roles.TechnicalAdmin).Order(StringComparer.Ordinal));
        Assert.Contains(Roles.TechnicalAdmin, Roles.StaffRolesFor(platform: false));
        Assert.DoesNotContain(Roles.TechnicalAdmin, Roles.StaffRolesFor(platform: true));
        Assert.DoesNotContain(Permissions.VerifyAuthorisation, Roles.PermissionsOf(Roles.TechnicalAdmin));
        Assert.DoesNotContain(Roles.PermissionsOf(Roles.TechnicalAdmin), p => p.StartsWith("exchange.", StringComparison.Ordinal));
    }

    [Fact]
    public void Integration_clients_may_hold_only_read_and_verify_permissions()
    {
        Assert.True(PermissionCatalogue.IntegrationAssignable(Permissions.ApplicationsRead));
        Assert.False(PermissionCatalogue.IntegrationAssignable(Permissions.ApplicationsDecide));
        Assert.False(PermissionCatalogue.IntegrationAssignable(Permissions.UsersManage));
        Assert.Contains(Permissions.UsersManage, PermissionCatalogue.AdminFloor);
        Assert.Contains(Permissions.RolesManage, PermissionCatalogue.AdminFloor);
    }

    [Theory]
    [InlineData("10.20.0.0/16", "10.20.5.9", true)]
    [InlineData("10.20.0.0/16", "10.21.0.1", false)]
    [InlineData("203.0.113.7", "203.0.113.7", true)]
    [InlineData("203.0.113.7", "203.0.113.8", false)]
    [InlineData("2001:db8::/48", "2001:db8::1", true)]
    public void A_call_is_allowed_only_from_the_clients_networks(string network, string address, bool expected) =>
        Assert.Equal(expected, SvcIntegrationClients.Contains(network, IPAddress.Parse(address)));

    [Theory]
    [InlineData("10.0.0.0/8", false)]
    [InlineData("0.0.0.0/0", true)]
    [InlineData("10.0.0.0/7", true)]
    [InlineData("::/0", true)]
    [InlineData("2001:db8::/32", false)]
    [InlineData("not-an-address", true)]
    public void Networks_wider_than_the_floor_are_refused(string network, bool refused) =>
        Assert.Equal(refused, SvcIntegrationClients.NetworkProblem(network) is not null);

    [Fact]
    public void Country_settings_are_checked_before_they_are_saved()
    {
        Assert.Empty(SvcCountrySettings.Problems(CountrySettingsBody.Defaults));
        var bad = new CountrySettingsBody(
            new BrandingSettings(Primary: "red", LoginBackdrop: "video", Logo: "data:text/html;base64,PHNjcmlwdD4="),
            new CaseHandlingSettings(DefaultDueHours: 0),
            new EvidenceSettings(MinFaceMatchConfidence: 1.5m));
        var problems = SvcCountrySettings.Problems(bad);
        Assert.Contains(problems, p => p.StartsWith("primary", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.StartsWith("loginBackdrop", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.StartsWith("logo", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.StartsWith("default due hours", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("face match", StringComparison.Ordinal));
        Assert.Empty(SvcCountrySettings.Problems(new CountrySettingsBody(new BrandingSettings(Primary: "#1f4e8c", LoginBackdrop: "globe"))));
    }
}
