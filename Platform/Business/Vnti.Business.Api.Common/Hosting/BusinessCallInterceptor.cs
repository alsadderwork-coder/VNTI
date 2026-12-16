using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Grpc.Core;
using Grpc.Core.Interceptors;
using Microsoft.Extensions.Logging;
using Vnti.Contracts.Business;
using Vnti.Core.Services;
using Vnti.Core.Services.Providers;

namespace Vnti.Business.Api.Common.Hosting;

/// <summary>Settings of one Business host.</summary>
public sealed record BusinessHostOptions(string Country, string? ApiKey);

/// <summary>
/// Every Business call (ADR-044): checks the country's shared key and the calling deployment, observes the outside
/// calls the adapter makes and reports them in the "vnti-provider-health" trailer, and turns an adapter's exception
/// into a gRPC status plus trailers from which the caller rebuilds the same exception the port would have thrown.
/// </summary>
public sealed partial class BusinessCallInterceptor(BusinessHostOptions options, ILogger<BusinessCallInterceptor> logger) : Interceptor
{
    private readonly byte[]? key = string.IsNullOrEmpty(options.ApiKey) ? null : Encoding.UTF8.GetBytes(options.ApiKey);

    public override async Task<TResponse> UnaryServerHandler<TRequest, TResponse>(TRequest request, ServerCallContext context, UnaryServerMethod<TRequest, TResponse> continuation)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(continuation);
        if (key is not null)
        {
            var presented = Encoding.UTF8.GetBytes(context.RequestHeaders.GetValue(BusinessMetadata.Key) ?? string.Empty);
            if (!CryptographicOperations.FixedTimeEquals(presented, key))
            {
                LogRefused(logger, context.Method, context.Peer);
                throw new RpcException(new Status(StatusCode.Unauthenticated, "business key missing or wrong"));
            }
        }

        if (context.RequestHeaders.GetValue(BusinessMetadata.Deployment) is not ("home" or "node"))
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, $"metadata {BusinessMetadata.Deployment} must be home or node"));
        }

        var outcome = ProviderCallObserver.Begin();
        try
        {
            var response = await continuation(request, context);
            context.ResponseTrailers.Add(BusinessMetadata.ProviderHealth, outcome.TrailerValue);
            return response;
        }
        catch (RpcException)
        {
            throw;
        }
        catch (Exception e)
        {
            throw Map(e, outcome, context);
        }
    }

    private RpcException Map(Exception exception, ProviderCallOutcome outcome, ServerCallContext context)
    {
        var trailers = new Metadata();
        StatusCode code;
        switch (exception)
        {
            case ProviderUnavailableException unavailable:
                code = StatusCode.Unavailable;
                trailers.Add(BusinessMetadata.Failure, BusinessMetadata.Failures.ProviderUnavailable);
                trailers.Add(BusinessMetadata.FailureDetail, unavailable.Provider);
                break;
            case ServiceProblemException problem:
                code = StatusCode.FailedPrecondition;
                trailers.Add(BusinessMetadata.Failure, BusinessMetadata.Failures.Problem);
                trailers.Add(BusinessMetadata.ProblemKind, problem.Kind.ToString());
                trailers.Add(BusinessMetadata.ProblemCode, problem.Code);
                trailers.Add(BusinessMetadata.FailureDetail, problem.Message);
                break;
            case HttpRequestException http:
                code = StatusCode.Unavailable;
                trailers.Add(BusinessMetadata.Failure, BusinessMetadata.Failures.Http);
                trailers.Add(BusinessMetadata.FailureDetail, http.StatusCode is { } status ? ((int)status).ToString(CultureInfo.InvariantCulture) : string.Empty);
                break;
            case OperationCanceledException:
                code = StatusCode.DeadlineExceeded;
                trailers.Add(BusinessMetadata.Failure, BusinessMetadata.Failures.Timeout);
                break;
            case JsonException:
                code = StatusCode.Internal;
                trailers.Add(BusinessMetadata.Failure, BusinessMetadata.Failures.BadResponse);
                break;
            default:
                LogFailed(logger, context.Method, exception);
                code = StatusCode.Internal;
                trailers.Add(BusinessMetadata.Failure, BusinessMetadata.Failures.Error);
                break;
        }

        trailers.Add(BusinessMetadata.ProviderHealth, outcome.TrailerValue);
        return new RpcException(new Status(code, exception.GetType().Name), trailers);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Business call {Method} from {Peer} refused: wrong or missing key")]
    private static partial void LogRefused(ILogger logger, string method, string peer);

    [LoggerMessage(Level = LogLevel.Error, Message = "Business call {Method} failed")]
    private static partial void LogFailed(ILogger logger, string method, Exception exception);
}
