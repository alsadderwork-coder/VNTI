using System.Net;

namespace Vnti.Business.Api.Common.Hosting;

/// <summary>How the outside systems answered during one Business call (ADR-044), reported to the caller in a trailer.</summary>
public sealed class ProviderCallOutcome
{
    private readonly Lock gate = new();

    public bool Called { get; private set; }

    /// <summary>The first failure seen, if any: a later success does not hide it.</summary>
    public string? Failure { get; private set; }

    /// <summary>The trailer value: "ok", "failed:&lt;detail&gt;", or "none" when no outside system was called.</summary>
    public string TrailerValue => Failure is { } failure ? $"failed:{failure}" : Called ? "ok" : "none";

    internal void Succeeded()
    {
        lock (gate)
        {
            Called = true;
        }
    }

    internal void Failed(string detail)
    {
        lock (gate)
        {
            Called = true;
            Failure ??= detail;
        }
    }
}

/// <summary>
/// Sits in every adapter's HTTP pipeline in the Business host. It classifies each outside call as FR-INT-007 does (a 5xx,
/// 408 or 429 answer, a timeout or a connection failure is a failure; any other answer means the system was reachable,
/// whatever its business result) and notes it on the current call's <see cref="ProviderCallOutcome"/>.
/// </summary>
public sealed class ProviderCallObserver : DelegatingHandler
{
    private static readonly AsyncLocal<ProviderCallOutcome?> Current = new();

    /// <summary>Starts observing the outside calls of one Business call.</summary>
    public static ProviderCallOutcome Begin() => Current.Value = new ProviderCallOutcome();

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        HttpResponseMessage response;
        try
        {
            response = await base.SendAsync(request, cancellationToken);
        }
        catch (HttpRequestException)
        {
            Current.Value?.Failed("connection failed");
            throw;
        }
        catch (OperationCanceledException)
        {
            Current.Value?.Failed("timeout");
            throw;
        }

        if ((int)response.StatusCode >= 500 || response.StatusCode is HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests)
        {
            Current.Value?.Failed($"HTTP {(int)response.StatusCode}");
        }
        else
        {
            Current.Value?.Succeeded();
        }

        return response;
    }
}
