using Microsoft.Extensions.Logging.Abstractions;
using Vnti.Api.Main.Node;

namespace Vnti.IntegrationTests.Transport;

/// <summary>A host may dispose a background service while it stops it (seen in CI on 30 December 2026: ObjectDisposedException at shutdown).</summary>
public sealed class HostedServiceStopTests
{
    [Fact]
    public async Task A_service_disposed_while_it_stops_ends_quietly()
    {
        var ct = TestContext.Current.CancellationToken;
        for (var i = 0; i < 20_000; i++)
        {
            var service = new CountryProfilePublisher(null!, NullLogger<CountryProfilePublisher>.Instance, TimeProvider.System);
            await Task.WhenAll(Task.Run(() => service.StopAsync(ct), ct), Task.Run(service.Dispose, ct));
        }
    }
}
