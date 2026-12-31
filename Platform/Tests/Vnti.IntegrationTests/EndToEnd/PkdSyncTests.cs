using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Vnti.Api.Common;
using Vnti.Infra.NHibernate;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// ADR-057: what a person pulls or uploads is in use at once, what a scheduled pull finds waits for one person (ADR-097). Both count what the trust store already
/// holds, refuse hosts that are not allowed, and need the trust-store.sync permission.
/// </summary>
public sealed class PkdSyncTests(PostgresFixture postgres)
{
    private static readonly string[] KenyaOnly = ["KEN"];

    [Fact]
    public async Task An_upload_is_used_at_once_and_a_scheduled_pull_waits_for_one_person()
    {
        await using var stack = await PilotStack.StartAsync(postgres, configureHome: (_, builder) =>
        {
            builder.UseSetting("TrustStore:Pkd:AllowedHosts:0", "simulators");
            builder.UseSetting("TrustStore:Pkd:AllowHttp", "true");
            builder.UseSetting("Seed:TrustMaterialRefreshSeconds", "0");
        });
        var ct = TestContext.Current.CancellationToken;
        var admin = stack.Client("home");
        PilotStack.UseToken(admin, await PilotStack.SignInAsync(admin, "/auth/v1/platform/login", "admin@platform.vnti.test", PilotStack.Password));

        // A host outside the allowed list is refused when the source is saved.
        var refused = await admin.PostAsJsonAsync("/api/platform/pkd/sources", new { name = "Elsewhere", url = "http://example.org/ml", countries = Array.Empty<string>(), enabled = true, pullEveryHours = 0 }, ct);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);

        // The simulator's signed master list holds the synthetic CSCAs the seeder already trusts: all held, none staged, signer verified.
        var source = await (await admin.PostAsJsonAsync("/api/platform/pkd/sources", new { name = "Synthetic master list", url = "http://simulators/pkd/v1/masterlist.ml", countries = Array.Empty<string>(), enabled = true, pullEveryHours = 24 }, ct))
            .EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>(ct);
        var run = await (await admin.PostAsync($"/api/platform/pkd/sources/{source.GetProperty("id").GetGuid()}/pull", null, ct)).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.True(run.GetProperty("succeeded").GetBoolean(), run.ToString());
        Assert.Equal(10, run.GetProperty("certificates").GetInt32());
        Assert.Equal(0, run.GetProperty("staged").GetInt32());
        Assert.Equal(10, run.GetProperty("duplicates").GetInt32());
        Assert.Contains("signature valid", run.GetProperty("signers").GetString(), StringComparison.Ordinal);
        Assert.Contains("already trusted", run.GetProperty("signers").GetString(), StringComparison.Ordinal);

        // An uploaded PEM with a new CSCA (and one of another country, filtered out) adds only the new one, in use at once.
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var kenya = Csca("CN=Synthetic upload CSCA, O=VNTI test, C=KE", key);
        using var otherKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var ghana = Csca("CN=Synthetic upload CSCA, O=VNTI test, C=GH", otherKey);
        var crl = new CertificateRevocationListBuilder().Build(kenya, System.Numerics.BigInteger.One, DateTimeOffset.UtcNow.AddDays(30), HashAlgorithmName.SHA256);
        var pem = PemEncoding.WriteString("CERTIFICATE", kenya.RawData) + "\n" + PemEncoding.WriteString("CERTIFICATE", ghana.RawData) + "\n" + PemEncoding.WriteString("X509 CRL", crl) + "\n";
        var upload = await (await admin.PostAsJsonAsync("/api/platform/pkd/uploads", new { fileName = "ken.pem", content = Convert.ToBase64String(System.Text.Encoding.ASCII.GetBytes(pem)), countries = KenyaOnly }, ct))
            .EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.Equal(1, upload.GetProperty("staged").GetInt32());
        Assert.Equal(1, upload.GetProperty("skipped").GetInt32());
        Assert.Equal(1, upload.GetProperty("crlsApplied").GetInt32());

        var anchors = await admin.GetFromJsonAsync<JsonElement>("/api/platform/trust-anchors", ct);
        var staged = anchors.EnumerateArray().Single(a => a.GetProperty("issuingCountry").GetString() == "KEN" && a.GetProperty("subject").GetString()!.Contains("upload", StringComparison.Ordinal));
        Assert.Equal("Active", staged.GetProperty("status").GetString());
        Assert.NotEqual(JsonValueKind.Null, staged.GetProperty("crlNextUpdate").ValueKind);

        var overview = await admin.GetFromJsonAsync<JsonElement>("/api/platform/pkd", ct);
        Assert.Equal(2, overview.GetProperty("runs").GetArrayLength());
        Assert.Equal(0, overview.GetProperty("pendingApproval").GetInt32());

        // ADR-097: nobody looked at what a scheduled pull finds, so it waits; one person puts it in use.
        using (var scope = stack.Home.Services.CreateScope())
        {
            var home = scope.ServiceProvider.GetRequiredService<UnitOfWork>();
            await home.Session.CreateQuery("delete from TrustAnchor where IssuingCountry = 'JOR'").ExecuteUpdateAsync(ct);
            await home.CommitAsync(ct);
        }

        (await admin.PostAsJsonAsync("/api/platform/pkd/sources", new { name = "Every hour", url = "http://simulators/pkd/v1/masterlist.ml", countries = Array.Empty<string>(), enabled = true, pullEveryHours = 1 }, ct)).EnsureSuccessStatusCode();
        await stack.Home.Services.GetRequiredService<HomeJobsWorker>().RunOnceAsync(ct);
        var waiting = (await admin.GetFromJsonAsync<JsonElement>("/api/platform/trust-anchors", ct)).EnumerateArray().Single(a => a.GetProperty("issuingCountry").GetString() == "JOR");
        Assert.Equal("PendingApproval", waiting.GetProperty("status").GetString());
        var activated = await (await admin.PostAsync($"/api/platform/trust-anchors/{waiting.GetProperty("id").GetGuid()}/approve", null, ct)).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.Equal("Active", activated.GetProperty("status").GetString());

        // Without trust-store.sync the PKD endpoints are closed.
        var reviewer = stack.Client("home");
        PilotStack.UseToken(reviewer, await PilotStack.SignInAsync(reviewer, "/auth/v1/platform/login", "reviewer@platform.vnti.test", PilotStack.Password));
        Assert.Equal(HttpStatusCode.Forbidden, (await reviewer.GetAsync("/api/platform/pkd", ct)).StatusCode);
    }

    private static X509Certificate2 Csca(string subject, ECDsa key)
    {
        var request = new CertificateRequest(subject, key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, true, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
        return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(10));
    }
}
