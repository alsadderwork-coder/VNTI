using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Vnti.Api.Common.Federation;
using Vnti.Core.Services;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;

namespace Vnti.Api.Common;

/// <summary>Request pipeline pieces shared by the API hosts.</summary>
public static class ApiPipeline
{
    /// <summary>
    /// Takes the client address from X-Forwarded-For, but only from the networks listed in
    /// ForwardedHeaders:TrustedNetworks (CIDR, for example the portal pods and the ingress). Rate limits are
    /// partitioned by client address, so without this every request behind a proxy shares one bucket.
    /// With no trusted network configured the header is ignored.
    /// </summary>
    public static void UseVntiForwardedHeaders(this IApplicationBuilder app, IConfiguration configuration)
    {
        var networks = configuration.GetSection("ForwardedHeaders:TrustedNetworks").Get<string[]>() ?? [];
        if (networks.Length == 0)
        {
            return;
        }

        var options = new ForwardedHeadersOptions { ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto };
        options.KnownProxies.Clear();
        options.KnownIPNetworks.Clear();
        foreach (var network in networks)
        {
            options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
        }

        app.UseForwardedHeaders(options);
    }

    /// <summary>
    /// Transaction boundary at the edge: after the handler returns, every unit of work the request
    /// used is committed. An exception skips the commit and the scope disposal rolls back.
    /// </summary>
    public static TBuilder WithUnitOfWork<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder
    {
        builder.AddEndpointFilter(async (context, next) =>
        {
            var result = await next(context);
            var services = context.HttpContext.RequestServices;
            await services.GetRequiredService<UnitOfWork>().CommitAsync(context.HttpContext.RequestAborted);
            if (services.GetKeyedService<UnitOfWork>(MessageDispatcher.VaultStoreKey) is { } vault)
            {
                await vault.CommitAsync(context.HttpContext.RequestAborted);
            }

            return result;
        });
        return builder;
    }

    /// <summary>Maps business refusals to RFC 9457 problem responses; anything else is a 500 without details.</summary>
    public static void UseVntiProblems(this IApplicationBuilder app) => app.UseExceptionHandler(errorApp => errorApp.Run(async context =>
    {
        var error = context.Features.Get<IExceptionHandlerFeature>()?.Error;
        var (status, code, detail) = error switch
        {
            ServiceProblemException p => (p.Kind switch
            {
                ProblemKind.NotFound => StatusCodes.Status404NotFound,
                ProblemKind.Conflict => StatusCodes.Status409Conflict,
                ProblemKind.Forbidden => StatusCodes.Status403Forbidden,
                ProblemKind.Unavailable => StatusCodes.Status503ServiceUnavailable,
                _ => StatusCodes.Status400BadRequest,
            }, p.Code, p.Message),
            NHibernate.StaleObjectStateException => (StatusCodes.Status409Conflict, "concurrent-change", "the record changed meanwhile; reload and try again"),
            BadHttpRequestException b => (b.StatusCode, "bad-request", "the request could not be read"),
            _ => (StatusCodes.Status500InternalServerError, "error", "an unexpected error occurred"),
        };
        context.Response.StatusCode = status;
        await Results.Problem(statusCode: status, title: code, detail: detail, extensions: new Dictionary<string, object?> { ["code"] = code, ["traceId"] = context.TraceIdentifier })
            .ExecuteAsync(context);
    }));

    public static IResult ToSignInResponse(Infra.Services.Identity.SignInResult result) => result.Succeeded
        ? Results.Ok(new { accessToken = result.AccessToken, refreshToken = result.RefreshToken, expiresIn = result.ExpiresInSeconds, account = result.Account })
        : Results.Json(new { error = result.Failure, code = result.Code, retryAt = result.RetryAt }, statusCode: StatusCodes.Status401Unauthorized);

    public static string Subject(this ClaimsPrincipal user) =>
        user.FindFirst("sub")?.Value ?? throw new InvalidOperationException("Authenticated principal without subject.");

    public static Guid AccountId(this ClaimsPrincipal user) => Guid.Parse(user.Subject());

    /// <summary>OP item 10: a check by permission, never by role name.</summary>
    public static bool Holds(this ClaimsPrincipal user, string permission) => user.FindAll(Core.Services.Security.VntiClaims.Permission).Any(c => c.Value == permission);

    public static string RoleOf(this ClaimsPrincipal user) => user.FindFirst(Core.Services.Security.VntiClaims.Role)?.Value ?? string.Empty;
}
