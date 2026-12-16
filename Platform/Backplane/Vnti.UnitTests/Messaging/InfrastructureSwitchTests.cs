using Vnti.Api.Common.Messaging;
using Vnti.Di;

namespace Vnti.UnitTests.Messaging;

/// <summary>ADR-043: the Redis and Kafka settings, both off unless switched on.</summary>
public sealed class InfrastructureSwitchTests
{
    [Fact]
    public void Both_are_off_by_default()
    {
        Assert.False(new KafkaSettings().Enabled);
        Assert.False(new RedisOptions().IsEnabled);
    }

    [Fact]
    public void Topic_and_group_names_are_per_deployment_and_valid_for_kafka()
    {
        var settings = new KafkaSettings { TopicPrefix = "vnti", GroupId = "vnti" };
        Assert.Equal("vnti.node-JM.local", settings.LocalTopic("node:JM"));
        Assert.Equal("vnti.home-TT.local", settings.LocalTopic("home:TT"));
        Assert.Equal("vnti.node-JM", settings.ConsumerGroup("node:JM"));
        Assert.Matches("^[A-Za-z0-9._-]+$", settings.LocalTopic("node:J M/x"));
    }

    [Fact]
    public void Redis_options_carry_database_credentials_and_do_not_abort_on_start()
    {
        var options = new RedisOptions { IsEnabled = true, ConnectionString = "redis:6379", DatabaseNumber = 3, Username = "vnti", Password = "synthetic" }
            .ToConfigurationOptions("vnti-node-JM");
        Assert.Equal(3, options.DefaultDatabase);
        Assert.Equal("vnti", options.User);
        Assert.Equal("synthetic", options.Password);
        Assert.False(options.AbortOnConnectFail);
        Assert.Equal("vnti-node-JM", options.ClientName);
    }

    [Fact]
    public void Redis_on_without_a_connection_string_is_refused()
    {
        Assert.Throws<InvalidOperationException>(() => new RedisOptions { IsEnabled = true }.ToConfigurationOptions("x"));
    }
}
