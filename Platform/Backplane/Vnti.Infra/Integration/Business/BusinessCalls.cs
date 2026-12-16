using System.Globalization;
using System.Text.Json;
using Grpc.Core;
using Vnti.Contracts.Business;
using Vnti.Core.Services;
using Vnti.Core.Services.Providers;

namespace Vnti.Infra.Integration.Business;

/// <summary>The country's Business host as this deployment calls it (ADR-044).</summary>
/// <param name="DeploymentKey">"home" or "node": which of the country's deployments is calling.</param>
/// <param name="ApiKey">The country's business key, sent with every call; empty only in development.</param>
public sealed record BusinessClientOptions(string DeploymentKey, string? ApiKey);

/// <summary>
/// Every call to the country's Business host (ADR-044) goes through here. It applies the country's adapter settings
/// (FR-ADM-001: a switched-off adapter is not called; the timeout in force is the call's deadline), records integration
/// health (FR-INT-007) from how the outside system answered (the host's "vnti-provider-health" trailer) or from the
/// call itself when the host could not be reached, and rebuilds the exception the adapter threw, so services handle
/// failures exactly as they did when the adapters ran in process.
/// </summary>
public sealed class BusinessCalls(BusinessClientOptions options, AdapterRegistry registry, AdapterHealthRecorder recorder, AdapterSettingsCache? settings = null)
{
    public async Task<TResponse> CallAsync<TResponse>(string adapterId, Func<CallOptions, AsyncUnaryCall<TResponse>> call, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(call);
        var timeout = registry.TimeoutFor(adapterId);
        if (settings is not null)
        {
            var setting = await settings.GetAsync(adapterId, cancellationToken);
            if (!setting.Enabled)
            {
                throw new AdapterSuspendedException(adapterId);
            }

            timeout = setting.Timeout;
        }

        var headers = new Metadata { { BusinessMetadata.Deployment, options.DeploymentKey } };
        if (!string.IsNullOrEmpty(options.ApiKey))
        {
            headers.Add(BusinessMetadata.Key, options.ApiKey);
        }

        using var invocation = call(new CallOptions(headers, DateTime.UtcNow.Add(timeout), cancellationToken));
        try
        {
            var response = await invocation.ResponseAsync;
            await RecordAsync(adapterId, invocation.GetTrailers().GetValue(BusinessMetadata.ProviderHealth), null);
            return response;
        }
        catch (RpcException e) when (!(e.StatusCode == StatusCode.Cancelled && cancellationToken.IsCancellationRequested))
        {
            var failure = e.Trailers.GetValue(BusinessMetadata.Failure);
            var fallback = e.StatusCode == StatusCode.DeadlineExceeded ? "timeout" : failure is null ? "business host unreachable" : null;
            await RecordAsync(adapterId, e.Trailers.GetValue(BusinessMetadata.ProviderHealth), fallback);
            throw Rebuild(adapterId, e, failure, timeout);
        }
    }

    private Task RecordAsync(string adapterId, string? health, string? callFailure)
    {
        if (callFailure is not null && health is null or "none" or "ok")
        {
            return recorder.RecordAsync(adapterId, false, callFailure);
        }

        return health switch
        {
            "ok" => recorder.RecordAsync(adapterId, true, null),
            { } value when value.StartsWith("failed:", StringComparison.Ordinal) => recorder.RecordAsync(adapterId, false, value["failed:".Length..]),
            _ => Task.CompletedTask, // the adapter called no outside system
        };
    }

    private static Exception Rebuild(string adapterId, RpcException e, string? failure, TimeSpan timeout)
    {
        var detail = e.Trailers.GetValue(BusinessMetadata.FailureDetail);
        return failure switch
        {
            BusinessMetadata.Failures.ProviderUnavailable => new ProviderUnavailableException(string.IsNullOrEmpty(detail) ? adapterId : detail, e),
            BusinessMetadata.Failures.Problem => new ServiceProblemException(
                Enum.TryParse<ProblemKind>(e.Trailers.GetValue(BusinessMetadata.ProblemKind), out var kind) ? kind : ProblemKind.Unavailable,
                e.Trailers.GetValue(BusinessMetadata.ProblemCode) ?? "provider-refused",
                detail ?? "the provider refused the request"),
            BusinessMetadata.Failures.Http => new HttpRequestException($"Adapter '{adapterId}' failed", e,
                int.TryParse(detail, NumberStyles.Integer, CultureInfo.InvariantCulture, out var status) ? (System.Net.HttpStatusCode)status : null),
            BusinessMetadata.Failures.BadResponse => new JsonException($"Adapter '{adapterId}' returned an unreadable answer", e),
            _ when failure == BusinessMetadata.Failures.Timeout || e.StatusCode == StatusCode.DeadlineExceeded =>
                new TaskCanceledException($"Adapter '{adapterId}' did not answer within {timeout.TotalSeconds:0} seconds.", e),
            _ => new ProviderUnavailableException(adapterId, e),
        };
    }
}
