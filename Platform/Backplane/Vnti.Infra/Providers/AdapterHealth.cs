using System.Net;
using Microsoft.Extensions.Logging;
using NHibernate;

namespace Vnti.Infra.Providers;

public enum AdapterState
{
    Unknown,
    Up,
    Degraded,
    Down,
}

/// <summary>Health of one adapter (FR-INT-007): all-time counters, the last 24 hours, and the current run of failures.</summary>
public sealed record AdapterHealthView(
    string AdapterId,
    AdapterState State,
    int Succeeded24h,
    int Failed24h,
    decimal? AvailabilityPercent24h,
    int ConsecutiveFailures,
    DateTimeOffset? LastSuccessAt,
    DateTimeOffset? LastFailureAt,
    string? LastError);

/// <summary>
/// Counts every outbound adapter call of this deployment in its primary store (FR-INT-007), so every
/// replica reports the same health. Recording runs in its own short transaction, outside the caller's
/// unit of work, so a failed business transaction still leaves the failure visible. A recording that
/// cannot be written is logged and never fails the call itself. Only the outcome is kept: no request
/// or response content.
/// </summary>
public sealed partial class AdapterHealthRecorder(ISessionFactory store, TimeProvider timeProvider, ILogger<AdapterHealthRecorder> logger)
{
    /// <summary>A run of this many failures without a success marks the adapter Down.</summary>
    public const int DownAfter = 3;

    // Each parameter appears once per statement: values are computed here, the database only adds them up.
    private const string UpsertTotals = """
        INSERT INTO adapter_health (adapter_id, succeeded, failed, consecutive_failures, last_success_at, last_failure_at, last_error, updated_at)
        VALUES (:id, :succeeded, :failed, :consecutive, :lastSuccess, :lastFailure, :error, :at)
        ON CONFLICT (adapter_id) DO UPDATE SET
            succeeded = adapter_health.succeeded + EXCLUDED.succeeded,
            failed = adapter_health.failed + EXCLUDED.failed,
            consecutive_failures = CASE WHEN EXCLUDED.succeeded > 0 THEN 0 ELSE adapter_health.consecutive_failures + 1 END,
            last_success_at = COALESCE(EXCLUDED.last_success_at, adapter_health.last_success_at),
            last_failure_at = COALESCE(EXCLUDED.last_failure_at, adapter_health.last_failure_at),
            last_error = CASE WHEN EXCLUDED.failed > 0 THEN EXCLUDED.last_error ELSE adapter_health.last_error END,
            updated_at = EXCLUDED.updated_at
        """;

    private const string UpsertHour = """
        INSERT INTO adapter_call_hour (adapter_id, hour, succeeded, failed)
        VALUES (:id, :hour, :succeeded, :failed)
        ON CONFLICT (adapter_id, hour) DO UPDATE SET
            succeeded = adapter_call_hour.succeeded + EXCLUDED.succeeded,
            failed = adapter_call_hour.failed + EXCLUDED.failed
        """;

    public async Task RecordAsync(string adapterId, bool succeeded, string? error)
    {
        try
        {
            var at = timeProvider.GetUtcNow().UtcDateTime;
            var hour = new DateTime(at.Year, at.Month, at.Day, at.Hour, 0, 0, DateTimeKind.Utc);
            using var session = store.OpenStatelessSession();
            using var transaction = session.BeginTransaction();
            await session.CreateSQLQuery(UpsertTotals)
                .SetParameter("id", adapterId)
                .SetParameter("succeeded", succeeded ? 1L : 0L)
                .SetParameter("failed", succeeded ? 0L : 1L)
                .SetParameter("consecutive", succeeded ? 0 : 1)
                .SetParameter("lastSuccess", succeeded ? at : (DateTime?)null, NHibernateUtil.UtcDateTime)
                .SetParameter("lastFailure", succeeded ? (DateTime?)null : at, NHibernateUtil.UtcDateTime)
                .SetParameter("error", succeeded ? null : error, NHibernateUtil.String)
                .SetParameter("at", at, NHibernateUtil.UtcDateTime)
                .ExecuteUpdateAsync(CancellationToken.None);
            await session.CreateSQLQuery(UpsertHour)
                .SetParameter("id", adapterId)
                .SetParameter("hour", hour, NHibernateUtil.UtcDateTime)
                .SetParameter("succeeded", succeeded ? 1 : 0)
                .SetParameter("failed", succeeded ? 0 : 1)
                .ExecuteUpdateAsync(CancellationToken.None);
            await transaction.CommitAsync(CancellationToken.None);
        }
        catch (Exception e)
        {
            LogRecordingFailed(logger, adapterId, e);
        }
    }

    /// <summary>Health of every monitored adapter declared for this deployment, including ones never called.</summary>
    public async Task<IReadOnlyList<AdapterHealthView>> ReadAsync(IEnumerable<string> adapterIds, CancellationToken cancellationToken)
    {
        using var session = store.OpenStatelessSession();
        var cutoff = timeProvider.GetUtcNow().AddHours(-24).UtcDateTime;
        var since = new DateTime(cutoff.Year, cutoff.Month, cutoff.Day, cutoff.Hour, 0, 0, DateTimeKind.Utc);
        var totals = (await session.CreateSQLQuery("SELECT adapter_id, consecutive_failures, last_success_at, last_failure_at, last_error FROM adapter_health")
                .ListAsync<object[]>(cancellationToken))
            .ToDictionary(r => (string)r[0], r => r);
        var recent = (await session.CreateSQLQuery("SELECT adapter_id, CAST(SUM(succeeded) AS integer) AS ok_count, CAST(SUM(failed) AS integer) AS failed_count FROM adapter_call_hour WHERE hour >= :since GROUP BY adapter_id")
                .SetParameter("since", since, NHibernateUtil.UtcDateTime)
                .ListAsync<object[]>(cancellationToken))
            .ToDictionary(r => (string)r[0], r => (Succeeded: Convert.ToInt32(r[1], System.Globalization.CultureInfo.InvariantCulture), Failed: Convert.ToInt32(r[2], System.Globalization.CultureInfo.InvariantCulture)));

        return adapterIds.Select(id =>
        {
            var (ok, failed) = recent.GetValueOrDefault(id);
            if (!totals.TryGetValue(id, out var row))
            {
                return new AdapterHealthView(id, AdapterState.Unknown, ok, failed, null, 0, null, null, null);
            }

            var consecutive = Convert.ToInt32(row[1], System.Globalization.CultureInfo.InvariantCulture);
            var state = consecutive >= DownAfter ? AdapterState.Down : consecutive > 0 || failed > 0 ? AdapterState.Degraded : AdapterState.Up;
            decimal? availability = ok + failed == 0 ? null : Math.Round(100m * ok / (ok + failed), 1);
            return new AdapterHealthView(id, state, ok, failed, availability, consecutive, Timestamp(row[2]), Timestamp(row[3]), row[4] as string is { Length: > 0 } e ? e : null);
        }).ToList();
    }

    private static DateTimeOffset? Timestamp(object? value) => value switch
    {
        DateTime d => new DateTimeOffset(DateTime.SpecifyKind(d, DateTimeKind.Utc)),
        DateTimeOffset o => o,
        _ => null,
    };

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not record a call to adapter {AdapterId}")]
    private static partial void LogRecordingFailed(ILogger logger, string adapterId, Exception exception);
}

/// <summary>
/// Sits in each outbound adapter's HTTP pipeline. It applies the country's settings (FR-ADM-001): a
/// switched-off adapter is not called, and the timeout in force bounds each call. It records whether
/// the provider answered (FR-INT-007): a 5xx, 408 or 429 answer, a timeout or a connection failure
/// counts as a failure; any other answer means the provider was reachable, whatever its business result.
/// </summary>
public sealed class AdapterCallHandler(string adapterId, AdapterHealthRecorder recorder, AdapterSettingsCache? settings, TimeSpan declaredTimeout) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var timeout = declaredTimeout;
        if (settings is not null)
        {
            var setting = await settings.GetAsync(adapterId, cancellationToken);
            if (!setting.Enabled)
            {
                throw new AdapterSuspendedException(adapterId);
            }

            timeout = setting.Timeout;
        }

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(timeout);
        HttpResponseMessage response;
        try
        {
            response = await base.SendAsync(request, deadline.Token);
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            await recorder.RecordAsync(adapterId, false, e is OperationCanceledException ? "timeout" : "connection failed");
            if (e is OperationCanceledException)
            {
                throw new TaskCanceledException($"Adapter '{adapterId}' did not answer within {timeout.TotalSeconds:0} seconds.", e);
            }

            throw;
        }

        var failed = (int)response.StatusCode >= 500 || response.StatusCode is HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests;
        await recorder.RecordAsync(adapterId, !failed, failed ? $"HTTP {(int)response.StatusCode}" : null);
        return response;
    }
}
