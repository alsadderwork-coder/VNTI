using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Vnti.Business.Api.Common;
using Vnti.Business.Api.Common.Adapters;
using Vnti.Business.Jordan;
using Vnti.Business.Jordan.Screening;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Assessments;
using Vnti.Core.Services.Providers;

namespace Vnti.UnitTests.Business;

/// <summary>The worked country adapter sample: Jordan's (synthetic) watchlist service behind the screening port.</summary>
public sealed class JordanWatchlistScreeningTests
{
    private static readonly ScreeningRequest Request = new("subj-0001", "LAYLA", "HADDAD", new DateOnly(1990, 3, 7), "JOR");

    private static readonly JordanWatchlistOptions Options = JordanWatchlistOptions.From("dev-key", null);

    [Fact]
    public async Task The_request_is_mapped_to_the_services_own_fields_with_the_credential_in_a_header()
    {
        var handler = new Handler(_ => Answer("subj-0001", Ok("UN"), Ok("NATIONAL")));
        var outcome = await Provider(handler).ScreenAsync(Request, CancellationToken.None);

        var sent = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, sent.Method);
        Assert.Equal("http://jo-watchlist.test/jor/watchlist/v2/inquiries", sent.Uri);
        Assert.Equal("dev-key", sent.ApiKey);
        using var body = JsonDocument.Parse(sent.Body);
        Assert.Equal("subj-0001", body.RootElement.GetProperty("inquiry_ref").GetString());
        var person = body.RootElement.GetProperty("person");
        Assert.Equal("LAYLA", person.GetProperty("first_name_latin").GetString());
        Assert.Equal("HADDAD", person.GetProperty("family_name_latin").GetString());
        Assert.Equal("07/03/1990", person.GetProperty("birth_date").GetString());
        Assert.Equal("JOR", person.GetProperty("nationality").GetString());
        Assert.Equal(["UN", "NATIONAL"], body.RootElement.GetProperty("lists").EnumerateArray().Select(l => l.GetString()));

        Assert.Equal(CheckStatus.Completed, outcome.Result.Status);
        Assert.Equal(CheckResultCodes.Clear, outcome.Result.ResultCode);
        Assert.Equal("JOWL-1", outcome.Result.Reference);
        Assert.Equal(["jo-watchlist/UN", "jo-watchlist/NATIONAL"], outcome.Sources.Select(s => s.Source));
        Assert.All(outcome.Sources, s => Assert.True(s.Available && s.Kind == ScreeningSourceKind.Official));
        Assert.Equal("ed-UN", outcome.Sources[0].ListVersion);
    }

    [Fact]
    public async Task A_hit_is_a_match_and_a_review_a_possible_match()
    {
        var hit = await Provider(new Handler(_ => Answer("subj-0001", [Ok("UN"), Ok("NATIONAL")], [Candidate("UN", "HIT", 97), Candidate("NATIONAL", "REVIEW", 71)])))
            .ScreenAsync(Request, CancellationToken.None);
        Assert.Equal(CheckResultCodes.Match, hit.Result.ResultCode);
        Assert.Collection(
            hit.Hits,
            h => Assert.Equal(("jo-watchlist/UN", ScreeningAggregation.HitMatch, 0.97m, "ed-UN", "list=UN; matched_on=birth_date,family_name"), (h.Source, h.MatchType, h.Confidence, h.ListVersion, h.MatchAttributes)),
            h => Assert.Equal(("jo-watchlist/NATIONAL", ScreeningAggregation.HitPossibleMatch, 0.71m), (h.Source, h.MatchType, h.Confidence)));

        var review = await Provider(new Handler(_ => Answer("subj-0001", [Ok("UN"), Ok("NATIONAL")], [Candidate("NATIONAL", "REVIEW", 71)])))
            .ScreenAsync(Request, CancellationToken.None);
        Assert.Equal(CheckResultCodes.PossibleMatch, review.Result.ResultCode);

        // A decision the adapter does not know goes to an officer; it is never dropped and never a match.
        var unknown = await Provider(new Handler(_ => Answer("subj-0001", [Ok("UN"), Ok("NATIONAL")], [Candidate("UN", "ESCALATE", 150)])))
            .ScreenAsync(Request, CancellationToken.None);
        Assert.Equal(CheckResultCodes.PossibleMatch, unknown.Result.ResultCode);
        Assert.Equal(1m, Assert.Single(unknown.Hits).Confidence);
    }

    [Fact]
    public async Task A_list_that_was_down_or_not_reported_makes_the_check_unavailable_never_clear()
    {
        var down = await Provider(new Handler(_ => Answer("subj-0001", Ok("UN"), new { code = "NATIONAL", edition = (string?)null, status = "DOWN" })))
            .ScreenAsync(Request, CancellationToken.None);
        Assert.Equal(CheckStatus.Unavailable, down.Result.Status);
        Assert.False(down.Sources.Single(s => s.Source == "jo-watchlist/NATIONAL").Available);

        var missing = await Provider(new Handler(_ => Answer("subj-0001", Ok("UN"))))
            .ScreenAsync(Request, CancellationToken.None);
        Assert.Equal(CheckStatus.Unavailable, missing.Result.Status);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task A_refusal_makes_the_check_unavailable(HttpStatusCode status)
    {
        var outcome = await Provider(new Handler(_ => new HttpResponseMessage(status))).ScreenAsync(Request, CancellationToken.None);
        Assert.Equal(CheckStatus.Unavailable, outcome.Result.Status);
        Assert.Equal(CheckResultCodes.Unavailable, outcome.Result.ResultCode);
    }

    [Fact]
    public async Task A_broken_answer_an_answer_for_another_inquiry_or_a_failed_connection_is_unavailable()
    {
        var broken = await Provider(new Handler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{not json", Encoding.UTF8, "application/json") }))
            .ScreenAsync(Request, CancellationToken.None);
        Assert.Equal(CheckStatus.Unavailable, broken.Result.Status);

        var other = await Provider(new Handler(_ => Answer("subj-9999", Ok("UN"), Ok("NATIONAL")))).ScreenAsync(Request, CancellationToken.None);
        Assert.Equal(CheckStatus.Unavailable, other.Result.Status);

        var failed = await Provider(new Handler(_ => throw new HttpRequestException("connection refused"))).ScreenAsync(Request, CancellationToken.None);
        Assert.Equal(CheckStatus.Unavailable, failed.Result.Status);
    }

    [Fact]
    public async Task Without_a_credential_the_service_is_not_called()
    {
        var handler = new Handler(_ => Answer("subj-0001", Ok("UN"), Ok("NATIONAL")));
        var outcome = await new JordanWatchlistScreeningProvider(Client(handler), JordanWatchlistOptions.From(" ", null), NullLogger<JordanWatchlistScreeningProvider>.Instance)
            .ScreenAsync(Request, CancellationToken.None);
        Assert.Empty(handler.Requests);
        Assert.Equal(CheckStatus.Unavailable, outcome.Result.Status);
    }

    [Fact]
    public void Lists_come_from_settings()
    {
        Assert.Equal(["UN", "NATIONAL"], JordanWatchlistOptions.From("k", null).Lists);
        Assert.Equal(["UN", "INTERPOL"], JordanWatchlistOptions.From("k", " un, interpol ,UN").Lists);
    }

    [Fact]
    public void Jordans_node_screens_with_its_watchlist_and_keeps_the_simulators_for_everything_else()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Providers:SimulatorBaseUrl"] = "http://simulators.test/",
            ["Business:Screening:ApiKey"] = "dev-key",
        }).Build();
        var services = new ServiceCollection().AddLogging();
        foreach (var deployment in new[] { CountryDeployment.Node, CountryDeployment.Home })
        {
            var builder = new CountryIntegrationBuilder(services, configuration, "JO", deployment);
            DefaultAdapters.Register(builder);
            new JordanIntegrations().Register(builder);
        }

        using var provider = services.BuildServiceProvider();
        Assert.IsType<JordanWatchlistScreeningProvider>(provider.GetRequiredKeyedService<IScreeningProvider>("node"));
        Assert.IsType<SimulatorSltdProvider>(provider.GetRequiredKeyedService<ISltdProvider>("node"));
        Assert.IsNotType<JordanWatchlistScreeningProvider>(provider.GetKeyedService<IScreeningProvider>("home"));
    }

    private static JordanWatchlistScreeningProvider Provider(Handler handler) =>
        new(Client(handler), Options, NullLogger<JordanWatchlistScreeningProvider>.Instance);

    private static HttpClient Client(Handler handler) => new(handler) { BaseAddress = new Uri("http://jo-watchlist.test/") };

    private static object Ok(string code) => new { code, edition = $"ed-{code}", status = "OK" };

    private static object Candidate(string list, string decision, int score) => new { list, decision, score, matched_on = new[] { "family_name", "birth_date" } };

    private static HttpResponseMessage Answer(string inquiryRef, params object[] lists) => Answer(inquiryRef, lists, []);

    private static HttpResponseMessage Answer(string inquiryRef, object[] lists, object[] candidates) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(JsonSerializer.Serialize(new { inquiry_ref = inquiryRef, service_ref = "JOWL-1", lists, candidates }), Encoding.UTF8, "application/json"),
        };

    private sealed record Sent(HttpMethod Method, string Uri, string? ApiKey, string Body);

    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<Sent> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add(new Sent(request.Method, request.RequestUri!.ToString(), request.Headers.TryGetValues(JordanWatchlistScreeningProvider.ApiKeyHeader, out var key) ? key.Single() : null, body));
            return respond(request);
        }
    }
}
