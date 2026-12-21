using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Vnti.Business.Api.Common;
using Vnti.Business.Api.Common.Adapters;
using Vnti.Business.Jamaica;
using Vnti.Business.Jamaica.Screening;
using Vnti.Business.TrinidadAndTobago;
using Vnti.Business.TrinidadAndTobago.Screening;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Assessments;
using Vnti.Core.Services.Providers;

namespace Vnti.UnitTests.Business;

/// <summary>The Jamaica and Trinidad and Tobago adapter samples: each maps its own (synthetic) contract to the screening port.</summary>
public sealed class NationalScreeningSamplesTests
{
    private static readonly string[] SurnameOnly = ["surname"];

    private static readonly ScreeningRequest Request = new("subj-0001", "ANDRE", "CAMPBELL", new DateOnly(1988, 4, 2), "JAM");

    [Fact]
    public async Task Jamaica_sends_a_bearer_token_and_iso_dates_and_maps_strong_and_weak_matches()
    {
        string? auth = null;
        string? body = null;
        var handler = new Handler(async request =>
        {
            auth = request.Headers.Authorization?.ToString();
            body = await request.Content!.ReadAsStringAsync();
            return Json(new
            {
                requestId = "subj-0001", caseNumber = "JMS-1", outcome = "MATCH",
                sources = new[] { new { name = "UN-SANCTIONS", version = "v1", reachable = true }, new { name = "JCF-WATCHLIST", version = "v2", reachable = true } },
                matches = new[] { new { source = "JCF-WATCHLIST", strength = "STRONG", similarity = 0.96m, fields = SurnameOnly }, new { source = "UN-SANCTIONS", strength = "WEAK", similarity = 1.4m, fields = Array.Empty<string>() } },
            });
        });
        var outcome = await Jamaica(handler, "tok").ScreenAsync(Request, CancellationToken.None);

        Assert.Equal("Bearer tok", auth);
        using var sent = JsonDocument.Parse(body!);
        Assert.Equal("1988-04-02", sent.RootElement.GetProperty("dateOfBirth").GetString());
        Assert.Equal("subj-0001", sent.RootElement.GetProperty("requestId").GetString());
        Assert.Equal(CheckResultCodes.Match, outcome.Result.ResultCode);
        Assert.Equal("JMS-1", outcome.Result.Reference);
        Assert.Equal(ScreeningAggregation.HitMatch, outcome.Hits.Single(h => h.Source == "jm-screening/JCF-WATCHLIST").MatchType);
        var weak = outcome.Hits.Single(h => h.Source == "jm-screening/UN-SANCTIONS");
        Assert.Equal((ScreeningAggregation.HitPossibleMatch, 1m, "v1"), (weak.MatchType, weak.Confidence, weak.ListVersion));
    }

    [Fact]
    public async Task Jamaica_is_unavailable_on_error_outcome_missing_source_wrong_request_or_no_token()
    {
        var sources = new[] { new { name = "UN-SANCTIONS", version = "v1", reachable = true }, new { name = "JCF-WATCHLIST", version = "v2", reachable = true } };
        Assert.Equal(CheckStatus.Unavailable, (await Jamaica(new Handler(_ => Task.FromResult(Json(new { requestId = "subj-0001", outcome = "ERROR", sources, matches = Array.Empty<object>() }))), "t").ScreenAsync(Request, CancellationToken.None)).Result.Status);
        Assert.Equal(CheckStatus.Unavailable, (await Jamaica(new Handler(_ => Task.FromResult(Json(new { requestId = "subj-0001", outcome = "NO_MATCH", sources = sources.Take(1), matches = Array.Empty<object>() }))), "t").ScreenAsync(Request, CancellationToken.None)).Result.Status);
        Assert.Equal(CheckStatus.Unavailable, (await Jamaica(new Handler(_ => Task.FromResult(Json(new { requestId = "other", outcome = "NO_MATCH", sources, matches = Array.Empty<object>() }))), "t").ScreenAsync(Request, CancellationToken.None)).Result.Status);
        Assert.Equal(CheckStatus.Unavailable, (await Jamaica(new Handler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized))), "t").ScreenAsync(Request, CancellationToken.None)).Result.Status);
        var called = false;
        Assert.Equal(CheckStatus.Unavailable, (await Jamaica(new Handler(_ => { called = true; return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)); }), null).ScreenAsync(Request, CancellationToken.None)).Result.Status);
        Assert.False(called);

        // An outcome that disagrees with its (missing) matches goes to an officer, never clear.
        var disagreeing = await Jamaica(new Handler(_ => Task.FromResult(Json(new { requestId = "subj-0001", outcome = "POSSIBLE_MATCH", sources, matches = Array.Empty<object>() }))), "t").ScreenAsync(Request, CancellationToken.None);
        Assert.Equal(CheckResultCodes.PossibleMatch, disagreeing.Result.ResultCode);
    }

    [Fact]
    public async Task Trinidad_sends_client_credentials_and_compact_dates_and_maps_exact_and_partial()
    {
        HttpRequestMessage? seen = null;
        string? body = null;
        var handler = new Handler(async request =>
        {
            seen = request;
            body = await request.Content!.ReadAsStringAsync();
            return Json(new
            {
                transactionId = "subj-0001",
                searchedLists = new[] { new { listId = "UNSC", listDate = "2026-12-01", searched = true }, new { listId = "TTPS-WL", listDate = "2026-12-10", searched = true } },
                results = new[] { new { listId = "TTPS-WL", matchCategory = "PARTIAL", percent = 72 } },
            });
        });
        var outcome = await Trinidad(handler, new TrinidadWatchlistCredentials("id", "secret")).ScreenAsync(Request, CancellationToken.None);

        Assert.Equal("id", seen!.Headers.GetValues("X-Client-Id").Single());
        Assert.Equal("secret", seen.Headers.GetValues("X-Client-Secret").Single());
        using var sent = JsonDocument.Parse(body!);
        Assert.Equal("19880402", sent.RootElement.GetProperty("subject").GetProperty("dob").GetString());
        Assert.Equal("CAMPBELL", sent.RootElement.GetProperty("subject").GetProperty("name").GetProperty("last").GetString());
        Assert.Equal(CheckResultCodes.PossibleMatch, outcome.Result.ResultCode);
        var hit = Assert.Single(outcome.Hits);
        Assert.Equal(("tt-watchlist/TTPS-WL", 0.72m, "2026-12-10"), (hit.Source, hit.Confidence, hit.ListVersion));
    }

    [Fact]
    public async Task Trinidad_is_unavailable_when_a_list_was_not_searched_or_credentials_are_missing()
    {
        var notSearched = await Trinidad(new Handler(_ => Task.FromResult(Json(new
        {
            transactionId = "subj-0001",
            searchedLists = new[] { new { listId = "UNSC", listDate = (string?)"2026-12-01", searched = true }, new { listId = "TTPS-WL", listDate = (string?)null, searched = false } },
            results = Array.Empty<object>(),
        }))), new TrinidadWatchlistCredentials("id", "secret")).ScreenAsync(Request, CancellationToken.None);
        Assert.Equal(CheckStatus.Unavailable, notSearched.Result.Status);

        var noSecret = await Trinidad(new Handler(_ => throw new InvalidOperationException("must not call")), new TrinidadWatchlistCredentials("id", " ")).ScreenAsync(Request, CancellationToken.None);
        Assert.Equal(CheckStatus.Unavailable, noSecret.Result.Status);

        var broken = await Trinidad(new Handler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("[", Encoding.UTF8, "application/json") })), new TrinidadWatchlistCredentials("id", "secret")).ScreenAsync(Request, CancellationToken.None);
        Assert.Equal(CheckStatus.Unavailable, broken.Result.Status);
    }

    [Fact]
    public void Both_countries_register_their_sample_and_only_simulator_calls_say_which_country_asks()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Providers:SimulatorBaseUrl"] = "http://simulators.test/",
            ["Business:Sltd:BaseUrl"] = "http://ncb.example.test/",
        }).Build();
        foreach (var (country, integrations, expected) in new (string, ICountryIntegrations, Type)[]
        {
            ("JM", new JamaicaIntegrations(), typeof(JamaicaScreeningProvider)),
            ("TT", new TrinidadAndTobagoIntegrations(), typeof(TrinidadWatchlistProvider)),
        })
        {
            var services = new ServiceCollection().AddLogging();
            var builder = new CountryIntegrationBuilder(services, configuration, country, CountryDeployment.Node);
            DefaultAdapters.Register(builder);
            integrations.Register(builder);
            using var provider = services.BuildServiceProvider();
            Assert.IsType(expected, provider.GetRequiredKeyedService<IScreeningProvider>("node"));

            var factory = provider.GetRequiredService<IHttpClientFactory>();
            var screening = factory.CreateClient($"business-{country}-node-{AdapterIds.Screening}");
            Assert.Equal(country, screening.DefaultRequestHeaders.GetValues(CountryIntegrationBuilder.SimulatorCountryHeader).Single());
            var sltd = factory.CreateClient($"business-{country}-node-{AdapterIds.Sltd}");
            Assert.False(sltd.DefaultRequestHeaders.Contains(CountryIntegrationBuilder.SimulatorCountryHeader));
        }
    }

    private static JamaicaScreeningProvider Jamaica(Handler handler, string? token) =>
        new(new HttpClient(handler) { BaseAddress = new Uri("http://jm.test/") }, token, NullLogger<JamaicaScreeningProvider>.Instance);

    private static TrinidadWatchlistProvider Trinidad(Handler handler, TrinidadWatchlistCredentials credentials) =>
        new(new HttpClient(handler) { BaseAddress = new Uri("http://tt.test/") }, credentials, NullLogger<TrinidadWatchlistProvider>.Instance);

    private static HttpResponseMessage Json(object body) =>
        new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json") };

    private sealed class Handler(Func<HttpRequestMessage, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => respond(request);
    }
}
