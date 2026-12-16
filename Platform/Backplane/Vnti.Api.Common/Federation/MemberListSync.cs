using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Vnti.Contracts.Federation;

namespace Vnti.Api.Common.Federation;

/// <summary>
/// Pulls every peer's member list and loads what verifies (ADR-032 B3): new or rotated entries, revocations.
/// Each entry is checked against the root this deployment pinned for its country, so verification never
/// depends on who served the list. A peer that cannot be reached is skipped until the next pass.
/// </summary>
public sealed partial class MemberListSync(TrustRegistry registry, IHttpClientFactory clients, FederationOptions options, string deploymentId, TimeProvider timeProvider, ILogger<MemberListSync> logger) : BackgroundService
{
    public const string ClientName = "federation-members";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // The trust bundle loads first at start; give it and the peers a moment before the first pull.
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(Math.Min(10, options.MemberListSyncSeconds)), timeProvider, stoppingToken);
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(options.MemberListSyncSeconds), timeProvider);
            do
            {
                await SyncOnceAsync(stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    /// <summary>One pass over all peers. Public for tests.</summary>
    public async Task<IReadOnlyDictionary<string, MemberListLoad>> SyncOnceAsync(CancellationToken cancellationToken)
    {
        var results = new Dictionary<string, MemberListLoad>(StringComparer.Ordinal);
        foreach (var (peer, baseUrl) in options.Peers)
        {
            // Peer keys use ':', '-' or '_' between kind and country (environment variable friendly), as in HttpFederationTransport.
            var separator = peer.IndexOfAny([':', '-', '_']);
            if (separator <= 0)
            {
                continue;
            }

            var publisher = $"{peer[..separator]}:{peer[(separator + 1)..].ToUpperInvariant()}";
            if (publisher == deploymentId)
            {
                continue;
            }

            try
            {
                using var client = clients.CreateClient(ClientName);
                var list = await client.GetStringAsync(new Uri(new Uri(baseUrl.TrimEnd('/') + "/"), Controllers.FederationController.MembersPath.TrimStart('/')), cancellationToken);
                var load = await MemberList.LoadAsync(list.Trim(), publisher, registry, timeProvider);
                results[publisher] = load;
                if (!load.Accepted)
                {
                    LogRejected(logger, publisher, load.Rejection);
                    continue;
                }

                foreach (var problem in load.Problems)
                {
                    LogItemRejected(logger, publisher, problem);
                }
            }
            catch (HttpRequestException e)
            {
                LogUnreachable(logger, publisher, e.Message);
            }
            catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                LogUnreachable(logger, publisher, "timeout");
            }
        }

        return results;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Member list from {Publisher} rejected: {Reason}")]
    private static partial void LogRejected(ILogger logger, string publisher, string? reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Member list from {Publisher}: item refused: {Problem}")]
    private static partial void LogItemRejected(ILogger logger, string publisher, string problem);

    [LoggerMessage(Level = LogLevel.Information, Message = "Member list from {Publisher} not reachable: {Reason}")]
    private static partial void LogUnreachable(ILogger logger, string publisher, string reason);
}
