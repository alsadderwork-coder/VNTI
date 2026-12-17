using System.Net.Http.Json;
using System.Text.Json;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Vnti.IntegrationTests.EndToEnd;

namespace Vnti.IntegrationTests.Infrastructure;

/// <summary>A single-node OpenSearch (security plugin off, as in the local chart values), started once.</summary>
public sealed class OpenSearchFixture : IAsyncLifetime
{
    public IContainer Container { get; } = new ContainerBuilder("opensearchproject/opensearch:3.9.0")
        .WithEnvironment("discovery.type", "single-node")
        .WithEnvironment("DISABLE_SECURITY_PLUGIN", "true")
        .WithEnvironment("DISABLE_INSTALL_DEMO_CONFIG", "true")
        .WithEnvironment("OPENSEARCH_JAVA_OPTS", "-Xms512m -Xmx512m")
        // A throwaway test node: a nearly full CI runner disk must not trip the flood-stage blocks
        // (seen on GitHub runners as "cluster create-index blocked").
        .WithEnvironment("cluster.routing.allocation.disk.threshold_enabled", "false")
        .WithPortBinding(9200, true)
        .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(r => r.ForPort(9200).ForPath("/_cluster/health")))
        .Build();

    public string Url => $"http://{Container.Hostname}:{Container.GetMappedPublicPort(9200)}";

    public async ValueTask InitializeAsync() => await Container.StartAsync();

    public async ValueTask DisposeAsync() => await Container.DisposeAsync();
}

/// <summary>
/// ADR-045 with OpenSearch:IsEnabled on: a case written in PostgreSQL reaches the destination's own case index through
/// the outbox, carries no personal fields, can be searched by officers, and a full rebuild gives the same result. The
/// home rebuilds its profile index from the vault.
/// </summary>
public sealed class OpenSearchSyncTests(PostgresFixture postgres, OpenSearchFixture search) : IClassFixture<OpenSearchFixture>
{
    [Fact]
    public async Task Cases_are_indexed_per_country_without_personal_fields()
    {
        var run = Guid.NewGuid().ToString("N")[..8];
        await using var stack = await PilotStack.StartAsync(postgres, (_, node) => On(node), (_, home) => On(home));
        var ct = TestContext.Current.CancellationToken;
        var home = stack.Client("home-tt"); // ADR-051: a visitor applying to TT is hosted by TT
        var sim = stack.Client("simulators");

        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");
        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, sim, $"search-{run}@example.test", ct));
        await TravellerFlow.ActivateProfileAsync(home, "Iris", $"Index{run}", $"SRC{run}"[..10].ToUpperInvariant(), ct);
        await TravellerFlow.ApplyAndPayAsync(home, sim, ["TT"], ct);
        await TravellerFlow.WaitForStatusAsync(home, "TT", "Granted", ct);

        var officer = await TravellerFlow.SignedInAsync(stack, "TT", "officer@tt.vnti.test");
        var hits = await PilotStack.WaitForAsync(
            () => officer.GetFromJsonAsync<JsonElement>("/api/countries/TT/search/cases?status=Granted", ct),
            h => h.GetArrayLength() > 0,
            "granted case in the TT index");
        var document = hits[0];
        Assert.StartsWith("TT", document.GetProperty("applicationNumber").GetString(), StringComparison.Ordinal);
        var raw = document.GetRawText();
        Assert.DoesNotContain($"Index{run}", raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("IRIS", raw, StringComparison.OrdinalIgnoreCase);

        var byNumber = await officer.GetFromJsonAsync<JsonElement>($"/api/countries/TT/search/cases?q={document.GetProperty("applicationNumber").GetString()}", ct);
        Assert.Equal(1, byNumber.GetArrayLength());

        // The JM node never sees TT's case: its own index has nothing for this run's application.
        var jmOfficer = await TravellerFlow.SignedInAsync(stack, "JM", "officer@jm.vnti.test");
        var jm = await jmOfficer.GetFromJsonAsync<JsonElement>($"/api/countries/JM/search/cases?q={document.GetProperty("applicationNumber").GetString()}", ct);
        Assert.Equal(0, jm.GetArrayLength());

        var admin = await TravellerFlow.SignedInAsync(stack, "TT", "admin@tt.vnti.test");
        var rebuilt = await (await admin.PostAsync("/api/countries/TT/search/reindex", null, ct)).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.True(rebuilt.GetProperty($"vnti{run}-tt-cases").GetInt32() >= 1);
        var afterRebuild = await PilotStack.WaitForAsync(
            () => officer.GetFromJsonAsync<JsonElement>($"/api/countries/TT/search/cases?q={document.GetProperty("applicationNumber").GetString()}", ct),
            h => h.GetArrayLength() == 1,
            "case after rebuild");
        Assert.Equal(document.GetProperty("id").GetString(), afterRebuild[0].GetProperty("id").GetString());

        void On(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
        {
            builder.UseSetting("OpenSearch:IsEnabled", "true");
            builder.UseSetting("OpenSearch:Url", search.Url);
            builder.UseSetting("OpenSearch:IndexPrefix", $"vnti{run}");
        }
    }
}
