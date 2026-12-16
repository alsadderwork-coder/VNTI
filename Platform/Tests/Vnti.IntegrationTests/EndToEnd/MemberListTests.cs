using System.Net.Http.Json;
using System.Text.Json;
using Vnti.Contracts.Federation;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// ADR-032 B: every node and home service publishes the member list it trusts; a country that pinned only the roots
/// rebuilds the whole membership from any member's list, and refuses a list presented under another name.
/// </summary>
public sealed class MemberListTests(PostgresFixture postgres)
{
    [Fact]
    public async Task A_country_rebuilds_the_membership_from_a_peers_published_list()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var bundle = TrustBundle.Parse(await File.ReadAllTextAsync(stack.Secrets.TrustBundlePath, ct));

        // A new deployment that pinned the member roots out of band and holds no entries yet.
        var fresh = new TrustRegistry(TimeProvider.System);
        bundle.PinRootsInto(fresh);
        var list = (await stack.IntegrationClient("TT").GetStringAsync("/federation/v1/members", ct)).Trim();

        var load = await MemberList.LoadAsync(list, "node:TT", fresh, TimeProvider.System);

        Assert.True(load.Accepted, load.Rejection);
        Assert.Empty(load.Problems);
        Assert.Equal(["home:JM", "home:TT", "node:JM", "node:TT"], fresh.Deployments());
        Assert.False((await MemberList.LoadAsync(list, "home:JM", new TrustRegistry(TimeProvider.System), TimeProvider.System)).Accepted);

        var status = await stack.IntegrationClient("home-jm").GetFromJsonAsync<JsonElement>("/federation/v1/members/status", ct);
        Assert.Equal("home:JM", status.GetProperty("deployment").GetString());
        Assert.Equal(4, status.GetProperty("members").GetArrayLength());
        Assert.Equal(0, status.GetProperty("conflicts").GetArrayLength());
    }
}
