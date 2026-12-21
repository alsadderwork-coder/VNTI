using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Vnti.Business.Jordan.Screening;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Assessments;
using Vnti.Core.Services.Providers;
using Vnti.Simulation.Api;
using ScreeningRequest = Vnti.Core.Services.Providers.ScreeningRequest;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>The worked adapter sample against its simulator: Jordan's adapter and the synthetic Jordanian watchlist agree on the contract.</summary>
public sealed class JordanWatchlistTests : IAsyncLifetime
{
    private readonly WebApplicationFactory<SimulatorsEntryPoint> simulators = new WebApplicationFactory<SimulatorsEntryPoint>()
        .WithWebHostBuilder(builder => builder.UseEnvironment("Testing"));

    [Fact]
    public async Task The_adapter_and_the_simulated_service_speak_the_same_contract()
    {
        var ct = TestContext.Current.CancellationToken;
        var adapter = Adapter("dev-key");

        var clear = await adapter.ScreenAsync(new ScreeningRequest("subj-1", "LAYLA", "HADDAD", new DateOnly(1990, 3, 7), "JOR"), ct);
        Assert.Equal((CheckStatus.Completed, CheckResultCodes.Clear), (clear.Result.Status, clear.Result.ResultCode));
        Assert.StartsWith("JOWL-", clear.Result.Reference);
        Assert.Equal(["UN-2026-12-01", "JO-NAT-2026.50"], clear.Sources.Select(s => s.ListVersion));

        var sanctioned = await adapter.ScreenAsync(new ScreeningRequest("subj-2", "OMAR", "SANCTIONTEST", new DateOnly(1980, 1, 1), "SYR"), ct);
        Assert.Equal(CheckResultCodes.Match, sanctioned.Result.ResultCode);
        Assert.Equal("jo-watchlist/UN", Assert.Single(sanctioned.Hits).Source);

        var watched = await adapter.ScreenAsync(new ScreeningRequest("subj-3", "SAMI", "WATCHTEST", new DateOnly(1985, 5, 5), "JOR"), ct);
        Assert.Equal(CheckResultCodes.PossibleMatch, watched.Result.ResultCode);

        simulators.Services.GetRequiredService<SimulatorState>().Outages["screening"] = true;
        var down = await adapter.ScreenAsync(new ScreeningRequest("subj-4", "LAYLA", "HADDAD", new DateOnly(1990, 3, 7), "JOR"), ct);
        Assert.Equal(CheckStatus.Unavailable, down.Result.Status);
    }

    [Fact]
    public async Task A_missing_credential_is_refused_by_the_service_and_reported_unavailable()
    {
        var client = simulators.CreateClient();
        using var response = await client.PostAsync(JordanWatchlistEndpoints.Path, new StringContent("{}", System.Text.Encoding.UTF8, "application/json"), TestContext.Current.CancellationToken);
        Assert.Equal(System.Net.HttpStatusCode.Unauthorized, response.StatusCode);

        var outcome = await Adapter(null).ScreenAsync(new ScreeningRequest("subj-5", "LAYLA", "HADDAD", new DateOnly(1990, 3, 7), "JOR"), TestContext.Current.CancellationToken);
        Assert.Equal(CheckStatus.Unavailable, outcome.Result.Status);
    }

    private JordanWatchlistScreeningProvider Adapter(string? apiKey) =>
        new(simulators.CreateClient(), JordanWatchlistOptions.From(apiKey, null), NullLogger<JordanWatchlistScreeningProvider>.Instance);

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync() => await simulators.DisposeAsync();
}
