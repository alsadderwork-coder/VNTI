using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Vnti.Business.Api.Common;
using Vnti.Business.Api.Common.Adapters;
using Vnti.Core.Services;
using Vnti.Core.Services.Providers;
using Vnti.Infra.Security;
using Vnti.Infra.Settings;

namespace Vnti.UnitTests.Providers;

/// <summary>ADR-075: the adapter to the country's Face API, the one-time tag, and the routing that never falls back to a simulator.</summary>
public sealed class RegulaFaceTests
{
    private const string Transaction = "3b1c9c0e-0d3f-4f43-9d0a-6f8e2a6f3c11";
    private const string Liveness = """{"code":0,"status":0,"tag":"tag-1","transactionId":"3b1c9c0e-0d3f-4f43-9d0a-6f8e2a6f3c11"}""";

    private static IdentityVerificationRequest Request(string? token = null) => new("t", "P", "KEN", "A1", "APP", "HOLDER", new DateOnly(1991, 3, 3), token ?? $"rgl1.{Transaction}.tag-1", ReferencePortrait: [1, 2, 3]);

    private static async Task<(IdentityVerificationResult Result, List<string> Calls)> VerifyAsync(string liveness, string match, HttpStatusCode delete = HttpStatusCode.NoContent)
    {
        var calls = new List<string>();
        using var http = new HttpClient(new Stub(r =>
        {
            calls.Add($"{r.Method} {r.RequestUri!.PathAndQuery}");
            return r.Method == HttpMethod.Delete ? new(delete)
                : new(HttpStatusCode.OK) { Content = new StringContent(r.Method == HttpMethod.Get ? liveness : match, Encoding.UTF8, "application/json") };
        })) { BaseAddress = new Uri("http://face-api/") };
        var result = await new RegulaFaceVerificationProvider(http, 0.75m, NullLogger<RegulaFaceVerificationProvider>.Instance).VerifyAsync("regula-face", Request(), TestContext.Current.CancellationToken);
        return (result, calls);
    }

    /// <summary>ADR-079: 1 is a printed document page and 2 the chip, in the vendor's image source list; the comparison depends on it.</summary>
    [Theory]
    [InlineData(false, 2, "chip portrait")]
    [InlineData(true, 1, "passport page")]
    public async Task The_provider_is_told_whether_the_portrait_is_printed(bool printed, int type, string method)
    {
        JsonElement sent = default;
        using var http = new HttpClient(new Stub(r =>
        {
            if (r.Method == HttpMethod.Post)
            {
                using var body = JsonDocument.Parse(r.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
                sent = body.RootElement.Clone();
            }

            return r.Method == HttpMethod.Delete ? new(HttpStatusCode.NoContent)
                : new(HttpStatusCode.OK) { Content = new StringContent(r.Method == HttpMethod.Get ? Liveness : Match("0.9"), Encoding.UTF8, "application/json") };
        })) { BaseAddress = new Uri("http://face-api/") };
        var result = await new RegulaFaceVerificationProvider(http, 0.75m, NullLogger<RegulaFaceVerificationProvider>.Instance).VerifyAsync("regula-face", Request() with { PrintedPortrait = printed }, TestContext.Current.CancellationToken);
        Assert.Equal(type, sent.GetProperty("images")[0].GetProperty("type").GetInt32());
        Assert.Contains(method, result.Evidence.Single(e => e.Kind == "FaceMatch").Method, StringComparison.Ordinal);
    }

    /// <summary>ADR-083: a page shows the photo large and often a second time small; the large one is shown to the traveller.</summary>
    [Theory]
    [InlineData("""{"code":0,"results":{"detections":[{"crop":"/9j/AQ==","roi":[300,300,40,60]},{"crop":"/9j/Ag==","roi":[10,20,200,280]}]}}""", 2)]
    [InlineData("""{"code":2,"results":{"detections":[]}}""", null)]
    [InlineData("""{"code":2}""", null)]
    public async Task The_largest_face_of_the_page_is_the_portrait(string answer, int? last)
    {
        JsonElement sent = default;
        using var http = new HttpClient(new Stub(r =>
        {
            Assert.Equal("/api/detect", r.RequestUri!.AbsolutePath);
            using var body = JsonDocument.Parse(r.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
            sent = body.RootElement.Clone();
            return new(HttpStatusCode.OK) { Content = new StringContent(answer, Encoding.UTF8, "application/json") };
        })) { BaseAddress = new Uri("http://face-api/") };
        var portrait = await new RegulaFaceVerificationProvider(http, 0.75m, NullLogger<RegulaFaceVerificationProvider>.Instance).PortraitAsync("regula-face", [1, 2, 3], TestContext.Current.CancellationToken);
        Assert.Equal(last, portrait?[^1]);
        Assert.Equal("AQID", sent.GetProperty("image").GetString());
        Assert.Equal(300, sent.GetProperty("processParam").GetProperty("outputImageParams").GetProperty("crop").GetProperty("size")[0].GetInt32());
    }

    [Theory]
    [InlineData("""{"code":200}""")]
    [InlineData("""{"code":203}""")]
    public async Task A_detection_that_did_not_run_says_nothing_about_the_picture(string answer)
    {
        using var http = new HttpClient(new Stub(_ => new(HttpStatusCode.OK) { Content = new StringContent(answer, Encoding.UTF8, "application/json") })) { BaseAddress = new Uri("http://face-api/") };
        await Assert.ThrowsAsync<ProviderUnavailableException>(() => new RegulaFaceVerificationProvider(http, 0.75m, NullLogger<RegulaFaceVerificationProvider>.Instance).PortraitAsync("regula-face", [1], TestContext.Current.CancellationToken));
    }

    private static string Match(string similarity, int code = 0) => $$"""{"code":{{code}},"results":[{"firstIndex":0,"secondIndex":1,"similarity":{{similarity}}}]}""";

    [Theory]
    [InlineData("0.99958", "Passed", "0.9995")]
    [InlineData("0.75", "Passed", "0.75")]
    [InlineData("0.74999", "Failed", "0.7499")]
    [InlineData("0.0085", "Failed", "0.0085")]
    public async Task The_threshold_decides_the_match_and_the_session_is_deleted(string similarity, string outcome, string confidence)
    {
        var (result, calls) = await VerifyAsync(Liveness, Match(similarity), HttpStatusCode.InternalServerError);
        Assert.Equal("Passed", result.Evidence.Single(e => e.Kind == "Liveness").Outcome);
        var match = result.Evidence.Single(e => e.Kind == "FaceMatch");
        Assert.Equal((outcome, decimal.Parse(confidence, System.Globalization.CultureInfo.InvariantCulture)), (match.Outcome, match.Confidence));
        Assert.Equal([$"GET /api/v2/liveness?transactionId={Transaction}", "POST /api/match", $"DELETE /api/v2/liveness?transactionId={Transaction}"], calls);
    }

    [Theory]
    [InlineData("""{"code":0,"status":1,"tag":"tag-1"}""", "Failed")]
    [InlineData("""{"code":246,"status":0,"tag":"tag-1"}""", "Failed")]
    [InlineData("""{"code":0,"status":null,"tag":"tag-1"}""", "Inconclusive")]
    [InlineData("""{"code":null,"status":null,"tag":"tag-1"}""", "Inconclusive")] // started, never finished
    [InlineData("""{"code":250,"status":1,"tag":"tag-1"}""", "Inconclusive")] // timed out: not a spoof
    [InlineData("""{"code":0,"status":0,"tag":"tag-2"}""", "Failed")]
    [InlineData("""{"code":0,"status":0}""", "Failed")]
    public async Task Without_confirmed_liveness_nothing_is_compared(string liveness, string outcome)
    {
        var (result, calls) = await VerifyAsync(liveness, Match("1"));
        Assert.Equal([outcome, "NotChecked"], result.Evidence.Select(e => e.Outcome));
        Assert.DoesNotContain("POST /api/match", calls);
    }

    /// <summary>ADR-076: the two aligned crops of the comparison are the photos officers see; a missing or damaged one is left out.</summary>
    [Theory]
    [InlineData("\"/9j/AA==\"", true)]
    [InlineData("\"not base64\"", false)]
    [InlineData("null", false)]
    public async Task The_crops_of_the_comparison_are_the_photos(string live, bool kept)
    {
        var match = $$"""{"code":0,"results":[{"firstIndex":0,"secondIndex":1,"similarity":0.99}],"detections":[{"imageIndex":0,"faces":[{"crop":"/9j/AQ=="}]},{"imageIndex":1,"faces":[{"crop":{{live}}}]}]}""";
        var (result, _) = await VerifyAsync(Liveness, match);
        Assert.Equal([0xFF, 0xD8, 0xFF, 0x01], result.Photos!.Passport);
        Assert.Equal(kept, result.Photos.Live is not null);
        Assert.Equal("Passed", result.Evidence.Single(e => e.Kind == "FaceMatch").Outcome);
    }

    [Fact]
    public async Task An_answer_without_a_comparison_is_inconclusive()
    {
        var (result, _) = await VerifyAsync(Liveness, """{"code":246,"results":[]}""");
        Assert.Equal("Inconclusive", result.Evidence.Single(e => e.Kind == "FaceMatch").Outcome);
    }

    [Fact]
    public async Task A_server_without_a_licence_is_unavailable_and_says_nothing_about_the_traveller()
    {
        await Assert.ThrowsAsync<ProviderUnavailableException>(() => VerifyAsync("""{"code":200,"status":1,"tag":"tag-1"}""", Match("1")));
        await Assert.ThrowsAsync<ProviderUnavailableException>(() => VerifyAsync(Liveness, """{"code":200,"results":[]}"""));
    }

    [Theory]
    [InlineData("99.9")] // a percentage: the scale changed, so stop rather than guess
    [InlineData("-0.1")]
    public async Task A_similarity_off_the_scale_is_no_result(string similarity) =>
        await Assert.ThrowsAsync<ProviderUnavailableException>(() => VerifyAsync(Liveness, Match(similarity)));

    [Fact]
    public async Task A_real_capture_never_reaches_the_simulators()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        var builder = new CountryIntegrationBuilder(services, new ConfigurationBuilder().Build(), "JM", CountryDeployment.Home);
        builder.AddAdapter<IIdentityVerificationProvider>(_ => new Country());
        FaceCaptureRouter.Register(builder);
        await using var provider = services.BuildServiceProvider();
        var port = provider.GetRequiredKeyedService<IIdentityVerificationProvider>("home");
        var ct = TestContext.Current.CancellationToken;
        Assert.Equal("country", (await port.VerifyAsync("sim-kyc-global", Request("face-1"), ct)).Provider);
        await Assert.ThrowsAsync<ProviderUnavailableException>(() => port.VerifyAsync("regula-face", Request(), ct));
        await Assert.ThrowsAsync<ProviderUnavailableException>(() => port.VerifyAsync("sim-kyc-global", Request(), ct));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("75")]
    public void A_threshold_off_the_scale_stops_the_host(string threshold) =>
        Assert.Throws<InvalidOperationException>(() => RegulaFaceOptions.From(new ConfigurationBuilder().AddInMemoryCollection([new("RegulaFace:MatchThreshold", threshold)]).Build()));

    [Fact]
    public void The_tag_is_bound_to_the_account_and_expires()
    {
        var clock = new ManualTimeProvider(new DateTimeOffset(2026, 12, 22, 12, 0, 0, TimeSpan.Zero));
        var terminal = new IdentityCaptureTerminal(new FieldProtector("k1", new byte[32], new byte[32]), new IdentityCaptureOptions { ServiceUrl = "https://face.example.test/" }, clock);
        var account = Guid.NewGuid();
        var view = terminal.Start(account);
        Assert.Equal(36, view.Tag.Length); // the column of the real Face API
        var token = new FaceCaptureToken(Transaction, view.Tag).ToString();
        Assert.True(token.Length <= 200);
        Assert.Equal(view.Tag, terminal.Check(account, token)!.Tag);
        Assert.NotEqual(view.Tag, terminal.Start(account).Tag);
        Assert.Equal("face", Assert.Throws<ServiceProblemException>(() => terminal.Check(Guid.NewGuid(), token)).Code);
        // Every character counts: the expiry, the nonce and the MAC.
        for (var i = token.Length - view.Tag.Length; i < token.Length; i++)
        {
            var changed = $"{token[..i]}{(token[i] == 'A' ? 'B' : 'A')}{token[(i + 1)..]}";
            Assert.Throws<ServiceProblemException>(() => terminal.Check(account, changed));
        }

        Assert.Throws<ServiceProblemException>(() => terminal.Check(account, token[..^1]));
        clock.Advance(IdentityCaptureTerminal.Lifetime + TimeSpan.FromSeconds(1));
        Assert.Contains("expired", Assert.Throws<ServiceProblemException>(() => terminal.Check(account, token)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Simulated_captures_stop_when_a_real_provider_is_configured_unless_a_demo_says_otherwise()
    {
        Assert.True(new IdentityCaptureOptions().AcceptsSimulated);
        Assert.False(new IdentityCaptureOptions { ServiceUrl = "https://face.example.test" }.AcceptsSimulated);
        Assert.True(new IdentityCaptureOptions { ServiceUrl = "https://face.example.test", AcceptSimulatedCaptures = true }.AcceptsSimulated);
        Assert.Throws<InvalidOperationException>(() => new IdentityCaptureOptions { ServiceUrl = "http://face.example.test" }.Validated(development: false));
        Assert.Throws<InvalidOperationException>(() => new IdentityCaptureOptions { ServiceUrl = "face.example.test" }.Validated(development: true));
        new IdentityCaptureOptions { ServiceUrl = "http://192.168.1.20:41101" }.Validated(development: true);

        // A real deployment never compares with the photo of a chip it could not verify.
        Assert.False(new IdentityCaptureOptions().CompareUnverifiedChips);
        Assert.Throws<InvalidOperationException>(() => new IdentityCaptureOptions { ServiceUrl = "https://face.example.test", CompareUnverifiedChips = true }.Validated(development: false));
        new IdentityCaptureOptions { ServiceUrl = "https://face.example.test", CompareUnverifiedChips = true }.Validated(development: true);
    }

    [Theory]
    [InlineData("rgl1.")]
    [InlineData("rgl1.only-one")]
    [InlineData("rgl1.a.b.c")]
    [InlineData("rgl1.a/../b.tag")]
    [InlineData("rgl1.a.tag with space")]
    [InlineData("face-123")]
    [InlineData(null)]
    public void A_malformed_token_is_not_a_capture(string? token) => Assert.False(FaceCaptureToken.TryParse(token, out _));

    private sealed class Country : IIdentityVerificationProvider
    {
        public Task<IdentityVerificationResult> VerifyAsync(string providerId, IdentityVerificationRequest request, CancellationToken cancellationToken) =>
            Task.FromResult(new IdentityVerificationResult("country", "NotPresent", []));
    }

    private sealed class Stub(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => Task.FromResult(answer(request));
    }
}
