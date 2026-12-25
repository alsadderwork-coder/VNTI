using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Microsoft.AspNetCore.Hosting;
using Npgsql;
using Vnti.IntegrationTests.EndToEnd;

namespace Vnti.IntegrationTests.Infrastructure;

/// <summary>A single-node RustFS, the object store the Helm chart and the compose file install (ADR-058). Synthetic test keys only.</summary>
public sealed class RustFsFixture : IAsyncLifetime
{
    public const string AccessKey = "vnti-test";
    public const string SecretKey = "vnti-test-secret-key";

    public IContainer Container { get; } = new ContainerBuilder("rustfs/rustfs:1.0.7")
        .WithEnvironment("RUSTFS_ADDRESS", ":9000")
        .WithEnvironment("RUSTFS_VOLUMES", "/data")
        .WithEnvironment("RUSTFS_ACCESS_KEY", AccessKey)
        .WithEnvironment("RUSTFS_SECRET_KEY", SecretKey)
        .WithPortBinding(9000, true)
        .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(r => r.ForPort(9000).ForPath("/health")))
        .Build();

    public string Url => $"http://{Container.Hostname}:{Container.GetMappedPublicPort(9000)}";

    public AmazonS3Client Client() => new(new BasicAWSCredentials(AccessKey, SecretKey), new AmazonS3Config { ServiceURL = Url, ForcePathStyle = true, UseHttp = true, AuthenticationRegion = "us-east-1" });

    public async ValueTask InitializeAsync() => await Container.StartAsync();

    public async ValueTask DisposeAsync() => await Container.DisposeAsync();
}

/// <summary>
/// ADR-058 with ObjectStorage:Enabled on every home and node: the ADR-040 document flow runs unchanged, the rows keep
/// only metadata and an object key, each deployment writes to its own bucket, the objects hold encrypted text (never
/// the file), and removing a document removes its object.
/// </summary>
public sealed class ObjectStorageTests(PostgresFixture postgres, RustFsFixture rustfs) : IClassFixture<RustFsFixture>
{
    [Fact]
    public async Task Documents_live_encrypted_in_each_countrys_bucket()
    {
        var run = Guid.NewGuid().ToString("N")[..8];
        await using var stack = await PilotStack.StartAsync(postgres, (country, node) => On(node, $"t{run}-node-{country.ToLowerInvariant()}"), (country, home) => On(home, $"t{run}-home-{country.ToLowerInvariant()}"));
        var ct = TestContext.Current.CancellationToken;
        var home = await ServiceContentTests.RunAsync(stack, ct);

        // Rows: metadata and a key, no content.
        var vaultRows = await RowsAsync(stack.VaultDatabases["JM"], "traveller_attachment", ct);
        Assert.NotEmpty(vaultRows);
        Assert.All(vaultRows, r => Assert.True(r.Protected is null && r.Key is not null, "vault row holds content"));
        var nodeRows = await RowsAsync(stack.NodeDatabases["JM"], "case_attachment", ct);
        Assert.Equal(3, nodeRows.Count); // the document the traveller sent, the passport photo and the live photo (ADR-076)
        Assert.All(nodeRows, r => Assert.True(r.Protected is null && r.Key!.StartsWith("case-attachments/", StringComparison.Ordinal), "case row holds content"));

        // Objects: in the deployment's own bucket, encrypted, never the PDF itself.
        using var s3 = rustfs.Client();
        var plain = Encoding.ASCII.GetString(ServiceContentTests.Ticket);
        foreach (var row in vaultRows)
        {
            Assert.StartsWith("traveller-attachments/", row.Key, StringComparison.Ordinal);
            var stored = await ReadAsync(s3, $"t{run}-home-jm", row.Key!, ct);
            Assert.DoesNotContain(plain, stored, StringComparison.Ordinal);
            Assert.DoesNotContain(Convert.ToBase64String(ServiceContentTests.Ticket), stored, StringComparison.Ordinal);
        }

        foreach (var row in nodeRows)
        {
            var stored = await ReadAsync(s3, $"t{run}-node-jm", row.Key!, ct);
            Assert.DoesNotContain(plain, stored, StringComparison.Ordinal);
            Assert.DoesNotContain(Convert.ToBase64String(ServiceContentTests.Ticket), stored, StringComparison.Ordinal);
            // The photos are PNG files: neither the file signature nor its base64 form. The letters "PNG" alone occur by chance in encrypted base64 text.
            Assert.DoesNotContain("PNG\r\n", stored, StringComparison.Ordinal);
            Assert.DoesNotContain("iVBORw0KGgo", stored, StringComparison.Ordinal);
            await Assert.ThrowsAnyAsync<AmazonS3Exception>(() => s3.GetObjectAsync($"t{run}-home-jm", row.Key, ct));
        }

        // Removing the profile copy removes its object; the copy sent with the application stays.
        var kept = Assert.Single((await home.GetFromJsonAsync<JsonElement>("/api/traveller/attachments", ct)).EnumerateArray());
        var keptId = kept.GetProperty("id").GetGuid();
        var keptKey = vaultRows.Single(r => r.Id == keptId).Key!;
        (await home.DeleteAsync($"/api/traveller/attachments/{keptId}", ct)).EnsureSuccessStatusCode();
        var missing = await Assert.ThrowsAnyAsync<AmazonS3Exception>(() => s3.GetObjectAsync($"t{run}-home-jm", keptKey, ct));
        Assert.Equal(System.Net.HttpStatusCode.NotFound, missing.StatusCode);
        foreach (var row in vaultRows.Where(r => r.Id != keptId))
        {
            Assert.NotEmpty(await ReadAsync(s3, $"t{run}-home-jm", row.Key!, ct));
        }
    }

    private void On(IWebHostBuilder builder, string bucket)
    {
        builder.UseSetting("ObjectStorage:Enabled", "true");
        builder.UseSetting("ObjectStorage:ServiceUrl", rustfs.Url);
        builder.UseSetting("ObjectStorage:AccessKey", RustFsFixture.AccessKey);
        builder.UseSetting("ObjectStorage:SecretKey", RustFsFixture.SecretKey);
        builder.UseSetting("ObjectStorage:Bucket", bucket);
    }

    private static async Task<string> ReadAsync(AmazonS3Client s3, string bucket, string key, CancellationToken ct)
    {
        using var response = await s3.GetObjectAsync(bucket, key, ct);
        using var reader = new StreamReader(response.ResponseStream);
        return await reader.ReadToEndAsync(ct);
    }

    private static async Task<List<(Guid Id, string? Protected, string? Key)>> RowsAsync(string connectionString, string table, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand($"SELECT id, content_protected, content_key FROM {table}", connection);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var rows = new List<(Guid, string?, string?)>();
        while (await reader.ReadAsync(ct))
        {
            rows.Add((reader.GetGuid(0), reader.IsDBNull(1) ? null : reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetString(2)));
        }

        return rows;
    }
}
