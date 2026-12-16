using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NHibernate;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Audit;
using Vnti.Core.Services.Security;
using Vnti.Infra.NHibernate.Drivers;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Security.Tokens;
using Vnti.Infra.Services.Audit;

namespace Vnti.Api.Common;

/// <summary>Endpoint and middleware plumbing shared by the home and node API hosts.</summary>
public static class ApiEndpointExtensions
{
    /// <summary>
    /// Node only: builds the CountryContext from the validated token and rejects any principal whose
    /// country is not this node's. Headers, query parameters and bodies are never consulted.
    /// </summary>
    public static IApplicationBuilder UseNodeCountryContext(this IApplicationBuilder app) => app.Use(async (context, next) =>
    {
        if (context.User.Identity?.IsAuthenticated == true)
        {
            var nodeCountry = context.RequestServices.GetRequiredService<DeploymentOptions>().ParseCountry(StoreKind.Node)!.Value;
            var claimed = context.User.FindFirst(VntiClaims.Country)?.Value;
            if (!CountryCode.TryParse(claimed, out var tokenCountry) || tokenCountry != nodeCountry)
            {
                await AccessDenial.AuditAsync(context, "country.mismatch", $"token country '{claimed}' is not this node's country");
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }

            context.Items[HttpCountryContextAccessor.ItemKey] = new CountryContext(
                tokenCountry,
                context.User.FindFirst("sub")?.Value ?? throw new InvalidOperationException("Token without subject."),
                context.User.FindFirst(VntiClaims.Role)?.Value,
                context.User.FindAll(VntiClaims.Permission).Select(c => c.Value));
        }

        await next(context);
    });

    /// <summary>Endpoints under /api/countries/{countryCode} must address the node's own country.</summary>
    public static RouteGroupBuilder MapCountryGroup(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapGroup("/api/countries/{countryCode}").AddEndpointFilter(async (context, next) =>
        {
            var http = context.HttpContext;
            var accessor = http.RequestServices.GetRequiredService<ICountryContextAccessor>();
            var routeValue = http.GetRouteValue("countryCode") as string;
            if (accessor.Current is null)
            {
                return Results.Unauthorized();
            }

            if (!CountryCode.TryParse(routeValue, out var routeCountry) || routeCountry != accessor.Current.Country)
            {
                await AccessDenial.AuditAsync(http, "country.route-mismatch", $"route country '{routeValue}' is not the caller's country");
                return Results.StatusCode(StatusCodes.Status403Forbidden);
            }

            return await next(context);
        });

    public static TBuilder RequirePermission<TBuilder>(this TBuilder builder, string permission)
        where TBuilder : IEndpointConventionBuilder
    {
        builder.WithMetadata(new RequiredPermissionAttribute(permission));
        builder.AddEndpointFilter(async (context, next) =>
        {
            var http = context.HttpContext;
            if (http.User.Identity?.IsAuthenticated != true)
            {
                return Results.Unauthorized();
            }

            if (!http.User.FindAll(VntiClaims.Permission).Any(c => c.Value == permission))
            {
                await AccessDenial.AuditAsync(http, "permission.denied", $"missing permission '{permission}'");
                return Results.StatusCode(StatusCodes.Status403Forbidden);
            }

            return await next(context);
        });
        return builder;
    }

    /// <summary>Anonymous endpoints every deployment exposes: health and its own JWKS.</summary>
    public static void MapVntiWellKnown(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/health", () => Results.Ok(new { status = "ok" })).AllowAnonymous();
        // ADR-043: readiness of the optional Redis and Kafka connections (Kubernetes readiness probe); 200 while degraded.
        endpoints.MapHealthChecks("/health/ready", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
        {
            Predicate = check => check.Tags.Contains("ready"),
        }).AllowAnonymous();
        endpoints.MapGet("/.well-known/jwks.json", (SvcAccessToken tokens) => Results.Json(tokens.GetJwks())).AllowAnonymous();
    }
}
