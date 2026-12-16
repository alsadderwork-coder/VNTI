using Grpc.Core;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Vnti.Contracts.Business;

namespace Vnti.Business.Api.Common.Hosting;

internal static class PortResolver
{
    /// <summary>The port registered for the calling deployment (metadata "vnti-deployment", checked by the interceptor).</summary>
    public static TPort Port<TPort>(this ServerCallContext context)
        where TPort : notnull =>
        context.GetHttpContext().RequestServices.GetRequiredKeyedService<TPort>(context.RequestHeaders.GetValue(BusinessMetadata.Deployment)!);
}
