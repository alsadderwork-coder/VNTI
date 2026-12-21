using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Logging.Abstractions;
using Vnti.Business.Api.Common;
using Vnti.Business.Jamaica.Screening;
using Vnti.Business.Jordan.Screening;
using Vnti.Business.TrinidadAndTobago.Screening;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Assessments;
using Vnti.Simulation.Api;
using ScreeningRequest = Vnti.Core.Services.Providers.ScreeningRequest;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// The simulator Checks page: watchlists and stolen documents kept in the simulators' database. National lists hit only in
/// their own country; the UN list and SLTD are shared; switches and the query log are per country. The three adapter
/// samples (JO, JM, TT) read the same lists through their own synthetic contracts.
/// </summary>
public sealed class SimulatorChecksTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Lists_are_kept_per_country_or_shared_and_each_adapter_sample_reads_them()
    {
        var ct = TestContext.Current.CancellationToken;
        var database = await postgres.CreateEmptyDatabaseAsync($"e2e_chk_{Guid.NewGuid():N}"[..20]);
        await using var simulators = new WebApplicationFactory<SimulatorsEntryPoint>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("Simulator:Checks:ConnectionString", database);
            builder.UseSetting("Simulator:Nodes:JM", "http://node-jm");
            builder.UseSetting("Simulator:Nodes:TT", "http://node-tt");
            builder.UseSetting("Simulator:Nodes:JO", "http://node-jo");
        });
        var api = simulators.CreateClient();
        var suffix = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        var jamaican = $"JMLIST{suffix}";
        var sanctioned = $"UNLIST{suffix}";

        // Jamaica's national list (match) and the shared UN list (review, any given name and date of birth).
        (await api.PostAsJsonAsync("/checks/v1/watchlist", new { country = "JM", surname = jamaican, givenNames = "Andre", dateOfBirth = "1988-04-02", decision = "match", reason = "synthetic case" }, ct)).EnsureSuccessStatusCode();
        (await api.PostAsJsonAsync("/checks/v1/watchlist", new { country = (string?)null, surname = sanctioned, decision = "review", reason = "synthetic sanctions" }, ct)).EnsureSuccessStatusCode();
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, (await api.PostAsJsonAsync("/checks/v1/watchlist", new { country = "JM", surname = "X", decision = "maybe", reason = "r" }, ct)).StatusCode);

        var jm = new JamaicaScreeningProvider(Client(simulators, "JM"), "test-token", NullLogger<JamaicaScreeningProvider>.Instance);
        var tt = new TrinidadWatchlistProvider(Client(simulators, "TT"), new TrinidadWatchlistCredentials("c", "s"), NullLogger<TrinidadWatchlistProvider>.Instance);
        var jo = new JordanWatchlistScreeningProvider(Client(simulators, "JO"), JordanWatchlistOptions.From("k", null), NullLogger<JordanWatchlistScreeningProvider>.Instance);

        // The national entry hits in Jamaica only, and only for that person.
        var person = new ScreeningRequest("subj-1", "ANDRE", jamaican, new DateOnly(1988, 4, 2), "JAM");
        var inJamaica = await jm.ScreenAsync(person, ct);
        Assert.Equal(CheckResultCodes.Match, inJamaica.Result.ResultCode);
        Assert.Equal("jm-screening/JCF-WATCHLIST", Assert.Single(inJamaica.Hits).Source);
        Assert.Equal(CheckResultCodes.Clear, (await tt.ScreenAsync(person with { SubjectRef = "subj-2" }, ct)).Result.ResultCode);
        Assert.Equal(CheckResultCodes.Clear, (await jo.ScreenAsync(person with { SubjectRef = "subj-3" }, ct)).Result.ResultCode);
        Assert.Equal(CheckResultCodes.Clear, (await jm.ScreenAsync(person with { SubjectRef = "subj-4", DateOfBirth = new DateOnly(1988, 4, 3) }, ct)).Result.ResultCode);

        // The UN entry hits in every country, as a possible match.
        var listed = new ScreeningRequest("subj-5", "ANY", sanctioned.ToLowerInvariant(), new DateOnly(1970, 1, 1), "SYR");
        foreach (var outcome in new[] { await jm.ScreenAsync(listed, ct), await tt.ScreenAsync(listed, ct), await jo.ScreenAsync(listed, ct) })
        {
            Assert.Equal(CheckResultCodes.PossibleMatch, outcome.Result.ResultCode);
        }

        // The generic screening service (other countries) reads the same lists, told the country by the header.
        var generic = await Client(simulators, "JM").PostAsJsonAsync("/screening/v1/checks", new { subjectRef = "subj-6", givenNames = "ANDRE", surname = jamaican, dateOfBirth = "1988-04-02", nationality = "JAM" }, ct);
        var hits = (await generic.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("hits");
        Assert.Equal("match", Assert.Single(hits.EnumerateArray()).GetProperty("matchType").GetString());

        // Switching Jamaica's screening off makes Jamaica's check unavailable and leaves Trinidad and Tobago's alone.
        (await api.PostAsync("/checks/v1/JM/screening/toggle", null, ct)).EnsureSuccessStatusCode();
        Assert.Equal(CheckStatus.Unavailable, (await jm.ScreenAsync(person with { SubjectRef = "subj-7" }, ct)).Result.Status);
        Assert.Equal(CheckStatus.Completed, (await tt.ScreenAsync(person with { SubjectRef = "subj-8" }, ct)).Result.Status);
        (await api.PostAsync("/checks/v1/JM/screening/toggle", null, ct)).EnsureSuccessStatusCode();

        // The query log is per country and holds the surname, never the date of birth.
        var log = await api.GetFromJsonAsync<JsonElement>("/checks/v1/log?country=TT", ct);
        Assert.All(log.EnumerateArray(), e => Assert.Equal("TT", e.GetProperty("country").GetString()));
        Assert.Contains(log.EnumerateArray(), e => e.GetProperty("subject").GetString() == jamaican);

        // The page shows Jamaica's list and the shared ones.
        var page = await api.GetStringAsync("/checks?country=JM", ct);
        Assert.Contains(jamaican, page, StringComparison.Ordinal);
        Assert.Contains(sanctioned, page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Stolen_documents_are_shared_and_survive_a_restart()
    {
        var ct = TestContext.Current.CancellationToken;
        var database = await postgres.CreateEmptyDatabaseAsync($"e2e_chk_{Guid.NewGuid():N}"[..20]);
        var number = $"S{Guid.NewGuid():N}"[..9].ToUpperInvariant();
        WebApplicationFactory<SimulatorsEntryPoint> Start() => new WebApplicationFactory<SimulatorsEntryPoint>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("Simulator:Checks:ConnectionString", database);
        });

        await using (var first = Start())
        {
            var reported = await first.CreateClient().PostAsJsonAsync("/checks/v1/stolen-documents", new { issuingCountry = "jor", number = $"{number[..4]} {number[4..]}", status = "lost", reportedBy = "JO" }, ct);
            reported.EnsureSuccessStatusCode();
            Assert.Equal(number, (await reported.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("number").GetString());
        }

        await using var second = Start();
        foreach (var country in new[] { "JM", "TT" })
        {
            var check = await Client(second, country).PostAsJsonAsync("/sltd/v1/checks", new { issuingCountry = "JOR", documentType = "P", documentNumber = number.ToLowerInvariant() }, ct);
            Assert.Equal("match", (await check.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("result").GetString());
        }

        // Another issuer's document with the same number is not the stolen one.
        var other = await Client(second, "JM").PostAsJsonAsync("/sltd/v1/checks", new { issuingCountry = "SYR", documentType = "P", documentNumber = number }, ct);
        Assert.Equal("clear", (await other.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("result").GetString());

        // Per-country switch: Trinidad and Tobago's SLTD is down, Jamaica's is not.
        (await second.CreateClient().PostAsync("/checks/v1/TT/sltd/toggle", null, ct)).EnsureSuccessStatusCode();
        Assert.Equal(System.Net.HttpStatusCode.ServiceUnavailable, (await Client(second, "TT").PostAsJsonAsync("/sltd/v1/checks", new { issuingCountry = "JOR", documentType = "P", documentNumber = number }, ct)).StatusCode);
        Assert.True((await Client(second, "JM").PostAsJsonAsync("/sltd/v1/checks", new { issuingCountry = "JOR", documentType = "P", documentNumber = number }, ct)).IsSuccessStatusCode);
    }

    private static HttpClient Client(WebApplicationFactory<SimulatorsEntryPoint> simulators, string country)
    {
        var client = simulators.CreateClient();
        client.DefaultRequestHeaders.Add(CountryIntegrationBuilder.SimulatorCountryHeader, country);
        return client;
    }
}
