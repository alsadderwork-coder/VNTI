using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using StackExchange.Redis;
using Testcontainers.Kafka;
using Testcontainers.Redis;
using Vnti.IntegrationTests.EndToEnd;

namespace Vnti.IntegrationTests.Infrastructure;

/// <summary>Real Redis and Kafka (KRaft) containers for <see cref="RedisKafkaTests"/>, started once.</summary>
public sealed class RedisKafkaFixture : IAsyncLifetime
{
    public RedisContainer Redis { get; } = new RedisBuilder("redis:8.2-alpine").Build();

    public KafkaContainer Kafka { get; } = new KafkaBuilder("apache/kafka:4.1.1").Build();

    public async ValueTask InitializeAsync() => await Task.WhenAll(Redis.StartAsync(), Kafka.StartAsync());

    public async ValueTask DisposeAsync()
    {
        await Redis.DisposeAsync();
        await Kafka.DisposeAsync();
    }
}

/// <summary>
/// ADR-043 with both switches on, as in production: every deployment caches through Redis (L2 + backplane) and its
/// local outbox messages (workflow advance, traveller notices) travel through Kafka. The application still reaches a
/// grant end to end, the cached settings live in Redis, an activation removes them there, and readiness reports both.
/// </summary>
public sealed class RedisKafkaTests(PostgresFixture postgres, RedisKafkaFixture infrastructure) : IClassFixture<RedisKafkaFixture>
{
    [Fact]
    public async Task Application_is_granted_with_redis_cache_and_kafka_transport_on()
    {
        var run = Guid.NewGuid().ToString("N")[..8];
        await using var stack = await PilotStack.StartAsync(postgres, (_, node) => On(node), (_, home) => On(home));
        var ct = TestContext.Current.CancellationToken;
        var home = stack.Client("home-tt"); // ADR-051: a visitor applying to TT is hosted by TT
        var sim = stack.Client("simulators");

        foreach (var host in new[] { "home", "JM", "TT" })
        {
            var ready = await stack.Client(host).GetAsync("/health/ready", ct);
            Assert.Equal(HttpStatusCode.OK, ready.StatusCode);
            Assert.Equal("Healthy", await ready.Content.ReadAsStringAsync(ct));
        }

        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");
        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, sim, $"kafka-{run}@example.test", ct));
        await TravellerFlow.ActivateProfileAsync(home, "Lena", $"Stream{run}", $"KAF{run}"[..10].ToUpperInvariant(), ct);
        await TravellerFlow.ApplyAndPayAsync(home, sim, ["TT"], ct);
        await TravellerFlow.WaitForStatusAsync(home, "TT", "Granted", ct);

        // The node's and the home's local messages went through their Kafka topics.
        using (var probe = new Confluent.Kafka.ConsumerBuilder<Confluent.Kafka.Ignore, Confluent.Kafka.Ignore>(new Confluent.Kafka.ConsumerConfig { BootstrapServers = infrastructure.Kafka.GetBootstrapAddress(), GroupId = $"probe-{run}" }).Build())
        {
            foreach (var deployment in new[] { "node-TT", "home-TT" })
            {
                var produced = Enumerable.Range(0, 3).Sum(p => probe.QueryWatermarkOffsets(new Confluent.Kafka.TopicPartition($"vnti-{run}.{deployment}.local", p), TimeSpan.FromSeconds(10)).High.Value);
                Assert.True(produced > 0, $"no local messages on the {deployment} topic");
            }
        }

        // The cached settings and catalogue are in Redis under each deployment's own prefix.
        var anonymous = stack.Client("JM");
        await anonymous.GetFromJsonAsync<JsonElement>("/settings/v1/branding", ct);
        await using var redis = await ConnectionMultiplexer.ConnectAsync(infrastructure.Redis.GetConnectionString());
        var server = redis.GetServer(redis.GetEndPoints()[0]);
        var keys = await PilotStack.WaitForAsync(() => Task.FromResult(server.Keys(pattern: "*vnti:*").Select(k => k.ToString()).ToList()), k => k.Any(x => x.EndsWith("settings:active", StringComparison.Ordinal)) && k.Any(x => x.EndsWith("catalogue:current", StringComparison.Ordinal)), "keys in Redis");
        Assert.Contains(keys, k => k.Contains("node:JM", StringComparison.Ordinal) || k.Contains("node-JM", StringComparison.Ordinal));

        // Activating new settings removes the cached copy from Redis (and, through the backplane, from every replica).
        var admin = await TravellerFlow.SignedInAsync(stack, "JM", "admin@jm.vnti.test");
        var users = await admin.GetFromJsonAsync<JsonElement>("/api/countries/JM/users", ct);
        var supervisorId = users.EnumerateArray().Single(u => u.GetProperty("email").GetString() == "supervisor@jm.vnti.test").GetProperty("id").GetGuid();
        (await admin.PostAsJsonAsync($"/api/countries/JM/users/{supervisorId}/exceptions", new { permission = "settings.manage", grant = true, startsAt = (DateTimeOffset?)null, endsAt = (DateTimeOffset?)null, reason = "Second administrator for the test" }, ct)).EnsureSuccessStatusCode();
        var draft = await (await admin.PostAsJsonAsync("/api/countries/JM/settings", new { name = "Kafka run", description = (string?)null, body = new { branding = new { title = $"Jamaica {run}" } } }, ct)).Content.ReadFromJsonAsync<JsonElement>(ct);
        var id = draft.GetProperty("id").GetGuid();
        (await admin.PostAsync($"/api/countries/JM/settings/{id}/submit", null, ct)).EnsureSuccessStatusCode();
        var second = await TravellerFlow.SignedInAsync(stack, "JM", "supervisor@jm.vnti.test");
        (await second.PostAsync($"/api/countries/JM/settings/{id}/activate", null, ct)).EnsureSuccessStatusCode();
        var branding = await stack.Client("JM").GetFromJsonAsync<JsonElement>("/settings/v1/branding", ct);
        Assert.Equal($"Jamaica {run}", branding.GetProperty("branding").GetProperty("title").GetString());

        void On(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
        {
            builder.UseSetting("Redis:IsEnabled", "true");
            builder.UseSetting("Redis:ConnectionString", infrastructure.Redis.GetConnectionString());
            builder.UseSetting("Kafka:Enabled", "true");
            builder.UseSetting("Kafka:BootstrapServers", infrastructure.Kafka.GetBootstrapAddress());
            builder.UseSetting("Kafka:TopicPrefix", $"vnti-{run}");
            builder.UseSetting("Kafka:GroupId", $"vnti-{run}");
            builder.UseSetting("Kafka:Partitions", "3");
            builder.UseSetting("Kafka:RetryBaseDelaySeconds", "1");
        }
    }
}
