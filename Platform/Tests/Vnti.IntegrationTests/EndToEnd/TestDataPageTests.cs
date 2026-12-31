using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Vnti.IntegrationTests.Infrastructure;
using Vnti.Simulation.Api;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// ADR-091: the local test page deletes one traveller with everything in the home country and every destination, leaves
/// other travellers and the audit logs alone, and the same person registers and applies again. Synthetic data only.
/// </summary>
public sealed class TestDataPageTests(PostgresFixture postgres, RustFsFixture rustfs) : IClassFixture<RustFsFixture>
{
    [Fact]
    public async Task A_deleted_traveller_leaves_nothing_behind_and_registers_again()
    {
        var run = Guid.NewGuid().ToString("N")[..8];
        await using var stack = await PilotStack.StartAsync(postgres, (c, node) => Store(node, $"t{run}-node-{c.ToLowerInvariant()}"), (c, home) => Store(home, $"t{run}-home-{c.ToLowerInvariant()}"),
            simulators => simulators.UseSetting("Simulator:TestData:Enabled", "true"));
        var ct = TestContext.Current.CancellationToken;
        var sim = stack.Simulators.CreateClient(new() { AllowAutoRedirect = false });
        var options = stack.Simulators.Services.GetRequiredService<TestDataOptions>();
        var keys = Directory.CreateTempSubdirectory("vnti-test-data").FullName;
        await File.WriteAllTextAsync(Path.Combine(keys, "access"), RustFsFixture.AccessKey, ct);
        await File.WriteAllTextAsync(Path.Combine(keys, "secret"), RustFsFixture.SecretKey, ct);
        (options.AccessKeyFile, options.SecretKeyFile) = (Path.Combine(keys, "access"), Path.Combine(keys, "secret"));
        (options.ObjectStorageUrl, options.BucketPrefix, options.ConnectionString) = (rustfs.Url, $"t{run}-", stack.VaultDatabases["JM"]);
        options.VaultPattern = Pattern(stack.VaultDatabases["JM"]);
        options.NodePattern = Pattern(stack.NodeDatabases["JM"]);
        await PilotStack.WaitForAsync(() => stack.Client("home").GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");

        // Another traveller, who must keep everything.
        var other = stack.Client("home");
        PilotStack.UseToken(other, await TravellerFlow.RegisterAndSignInAsync(other, sim, $"other-{run}@example.test", ct));
        await TravellerFlow.ActivateProfileAsync(other, "Omar", $"Other{run}"[..11], $"OT{Random.Shared.Next(1000000, 9999999)}", ct, nationality: "GBR");
        await TravellerFlow.ApplyAndPayAsync(other, sim, ["JM"], ct);
        await TripTests.GrantAsync(stack, other, ct);

        // The traveller: two countries, a trip, and what the airline and the border recorded.
        var email = $"again_{run}@example.test";
        var passport = $"AG{Random.Shared.Next(1000000, 9999999)}";
        var surname = $"Again{run}"[..11];
        var traveller = stack.Client("home");
        PilotStack.UseToken(traveller, await TravellerFlow.RegisterAndSignInAsync(traveller, sim, email, ct));
        await TravellerFlow.ActivateProfileAsync(traveller, "Leah", surname, passport, ct, nationality: "GBR");
        await TravellerFlow.ApplyAndPayAsync(traveller, sim, ["JM", "TT"], ct, primary: "JM");
        await TripTests.GrantAsync(stack, traveller, ct);
        await TravellerFlow.WaitForStatusAsync(traveller, "TT", "Granted", ct);
        var draftId = (await traveller.GetFromJsonAsync<JsonElement>("/api/traveller/applications", ct)).EnumerateArray().Single(a => a.GetProperty("destination").GetString() == "TT").GetProperty("id").GetGuid();
        var departure = DateTimeOffset.UtcNow.AddHours(3);
        var trip = await traveller.PostAsJsonAsync("/api/traveller/trips", new
        {
            draftId, mode = "air", carrier = "BW", serviceNumber = "BW414", arrivalDate = DateOnly.FromDateTime(departure.UtcDateTime), departureDate = DateOnly.FromDateTime(departure.UtcDateTime), purpose = "business", stayDays = 7, passportConfirmed = true, faceToken = $"face-{Guid.NewGuid():N}",
        }, ct);
        Assert.True(trip.IsSuccessStatusCode, await trip.Content.ReadAsStringAsync(ct));
        await PilotStack.WaitForAsync(() => traveller.GetFromJsonAsync<JsonElement>("/api/traveller/trips", ct), t => t[0].GetProperty("status").GetString() != "checking", "trip answered");
        (await sim.PostAsJsonAsync("/carrier/v1/TT/bookings", new { documentNumber = passport, issuingCountry = "GBR", expectedArrival = DateOnly.FromDateTime(departure.UtcDateTime), flight = "BW414", recordId = $"b-{run}" }, ct)).EnsureSuccessStatusCode();
        (await sim.PostAsJsonAsync("/border/v1/TT/crossings", new { documentNumber = passport, issuingCountry = "GBR", direction = "Entry", at = DateTimeOffset.UtcNow, eventId = $"e-{run}" }, ct)).EnsureSuccessStatusCode();
        Assert.Equal(1, await CountAsync(stack.NodeDatabases["TT"], "movement_event", ct));

        // The page: the list, what will go, and nothing is deleted by looking or from another site.
        Assert.Contains(email, await sim.GetStringAsync("/test-data", ct), StringComparison.Ordinal);
        var confirm = await sim.GetStringAsync($"/test-data?email={Uri.EscapeDataString(email)}", ct);
        foreach (var text in new[] { "Jamaica", "Trinidad and Tobago", "1 trip<", "1 border crossing", "1 booking" })
        {
            Assert.Contains(text, confirm, StringComparison.Ordinal);
        }

        using (var foreign = new HttpRequestMessage(HttpMethod.Post, "/test-data/delete") { Content = new FormUrlEncodedContent([new("email", email)]) })
        {
            foreign.Headers.Add("Origin", "https://elsewhere.test");
            Assert.Equal(HttpStatusCode.Forbidden, (await sim.SendAsync(foreign, ct)).StatusCode);
        }

        var filesBefore = await FilesAsync(run, ct);
        var deleted = await sim.PostAsync("/test-data/delete", new FormUrlEncodedContent([new("email", email)]), ct);
        Assert.Equal((HttpStatusCode.Redirect, $"/test-data?deleted={Uri.EscapeDataString(email)}&left=0"), (deleted.StatusCode, deleted.Headers.Location?.OriginalString));

        // Nothing of the traveller is left; the other one is untouched; no row lost its parent.
        Assert.Contains("Nothing was found", await sim.GetStringAsync($"/test-data?email={Uri.EscapeDataString(email)}", ct), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Unauthorized, (await stack.Client("home").PostAsJsonAsync("/auth/v1/login", new { email, password = PilotStack.Password }, ct)).StatusCode);
        Assert.Equal(1, await CountAsync(stack.NodeDatabases["JM"], "destination_application", ct));
        Assert.Equal(0, await CountAsync(stack.NodeDatabases["TT"], "movement_event", ct));
        Assert.Equal(0, await CountAsync(stack.NodeDatabases["TT"], "destination_application", ct));
        Assert.Equal(1, await CountAsync(stack.VaultDatabases["JM"], "traveller", ct));
        Assert.Equal("Granted", Assert.Single((await other.GetFromJsonAsync<JsonElement>("/api/traveller/applications", ct)).EnumerateArray()).GetProperty("status").GetString());
        foreach (var database in stack.VaultDatabases.Values.Concat(stack.NodeDatabases.Values))
        {
            Assert.Empty(await OrphansAsync(database, ct));
        }

        var filesAfter = await FilesAsync(run, ct);
        Assert.True(filesAfter > 0 && filesAfter < filesBefore, $"{filesBefore} files before, {filesAfter} after");
        var supervisor = await TravellerFlow.SignedInAsync(stack, "JM", "supervisor@jm.vnti.test");
        Assert.True((await supervisor.GetFromJsonAsync<JsonElement>("/api/countries/JM/audit/verify", ct)).GetProperty("isIntact").GetBoolean());

        // The same e-mail address, person and passport, from the start to a granted application.
        var again = stack.Client("home");
        PilotStack.UseToken(again, await RegisterAgainAsync(again, sim, email, ct));
        await TravellerFlow.ActivateProfileAsync(again, "Leah", surname, passport, ct, nationality: "GBR");
        await TravellerFlow.ApplyAndPayAsync(again, sim, ["JM", "TT"], ct, primary: "JM");
        await TripTests.GrantAsync(stack, again, ct);
        await TravellerFlow.WaitForStatusAsync(again, "TT", "Granted", ct);
    }

    /// <summary>The mailbox still holds the first code, so the newest one is read.</summary>
    private static async Task<string> RegisterAgainAsync(HttpClient home, HttpClient sim, string email, CancellationToken ct)
    {
        (await home.PostAsJsonAsync("/auth/v1/register", new { email, password = PilotStack.Password, displayName = "Synthetic traveller" }, ct)).EnsureSuccessStatusCode();
        await PilotStack.WaitForAsync(async () =>
        {
            foreach (var mail in (await sim.GetFromJsonAsync<JsonElement>($"/notifications/v1/messages?to={Uri.EscapeDataString(email)}", ct)).EnumerateArray())
            {
                var code = mail.GetProperty("body").GetString()!.Split(' ').FirstOrDefault(w => w.Length == 7 && w.EndsWith('.'))?.TrimEnd('.');
                if (code is not null && (await home.PostAsJsonAsync("/auth/v1/verify-email", new { email, code }, ct)).IsSuccessStatusCode)
                {
                    return true;
                }
            }

            return false;
        }, verified => verified, "the new verification code");
        return await PilotStack.SignInAsync(home, "/auth/v1/login", email, PilotStack.Password);
    }

    private void Store(IWebHostBuilder builder, string bucket)
    {
        builder.UseSetting("ObjectStorage:Enabled", "true");
        builder.UseSetting("ObjectStorage:ServiceUrl", rustfs.Url);
        builder.UseSetting("ObjectStorage:AccessKey", RustFsFixture.AccessKey);
        builder.UseSetting("ObjectStorage:SecretKey", RustFsFixture.SecretKey);
        builder.UseSetting("ObjectStorage:Bucket", bucket);
    }

    private static string Pattern(string connectionString) => $"^{Regex.Replace(new NpgsqlConnectionStringBuilder(connectionString).Database!, "_jm_", "_([a-z]{2})_")}$";

    private async Task<int> FilesAsync(string run, CancellationToken ct)
    {
        using var client = rustfs.Client();
        var count = 0;
        foreach (var bucket in (await client.ListBucketsAsync(ct)).Buckets.Where(b => b.BucketName.StartsWith($"t{run}-", StringComparison.Ordinal)))
        {
            count += (await client.ListObjectsV2Async(new() { BucketName = bucket.BucketName }, ct)).S3Objects?.Count ?? 0;
        }

        return count;
    }

    private static async Task<long> CountAsync(string database, string table, CancellationToken ct)
    {
        await using var source = NpgsqlDataSource.Create(database);
        await using var command = source.CreateCommand($"SELECT count(*) FROM {table}");
        return (long)(await command.ExecuteScalarAsync(ct))!;
    }

    private static async Task<List<string>> OrphansAsync(string database, CancellationToken ct)
    {
        await using var source = NpgsqlDataSource.Create(database);
        var checks = new List<string>();
        await using (var command = source.CreateCommand("""
            SELECT format('SELECT count(*) FROM %s c WHERE c.%I IS NOT NULL AND NOT EXISTS (SELECT 1 FROM %s p WHERE p.%I = c.%I)', k.conrelid::regclass, ca.attname, k.confrelid::regclass, pa.attname, ca.attname)
            FROM pg_constraint k
            JOIN pg_attribute ca ON ca.attrelid = k.conrelid AND ca.attnum = k.conkey[1]
            JOIN pg_attribute pa ON pa.attrelid = k.confrelid AND pa.attnum = k.confkey[1]
            WHERE k.contype = 'f'
            """))
        await using (var reader = await command.ExecuteReaderAsync(ct))
        {
            while (await reader.ReadAsync(ct))
            {
                checks.Add(reader.GetString(0));
            }
        }

        Assert.NotEmpty(checks);
        var orphans = new List<string>();
        foreach (var check in checks)
        {
            await using var command = source.CreateCommand(check);
            if ((long)(await command.ExecuteScalarAsync(ct))! > 0)
            {
                orphans.Add(check);
            }
        }

        return orphans;
    }
}
