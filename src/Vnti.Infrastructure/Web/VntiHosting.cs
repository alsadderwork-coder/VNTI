using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using NHibernate;
using Vnti.Application.Audit;
using Vnti.Application.Security;
using Vnti.Domain.Shared;
using Vnti.Infrastructure.Audit;
using Vnti.Infrastructure.Persistence;
using Vnti.Infrastructure.Security.Tokens;

namespace Vnti.Infrastructure.Web;

/// <summary>Composition shared by the hub and node API hosts.</summary>
public static class VntiHosting
{
    public const string VaultStoreKey = "vault";

    public static WebApplicationBuilder AddVntiDeployment(this WebApplicationBuilder builder, StoreKind primaryStore)
    {
        var options = builder.Configuration.GetSection(DeploymentOptions.Section).Get<DeploymentOptions>()
            ?? throw new InvalidOperationException("Missing Deployment configuration.");
        ArgumentException.ThrowIfNullOrWhiteSpace(options.Issuer, "Deployment:Issuer");
        ArgumentException.ThrowIfNullOrWhiteSpace(options.Audience, "Deployment:Audience");
        var country = options.ParseCountry(primaryStore);
        var services = builder.Services;

        services.AddSingleton(options);
        services.AddSingleton(TimeProvider.System);
        services.AddHttpContextAccessor();
        services.AddSingleton<ICountryContextAccessor, HttpCountryContextAccessor>();

        // Tokens (ADR-020): one RS256 key ring per deployment.
        var retention = TimeSpan.FromMinutes(options.AccessTokenMinutes) + TokenIssuerOptions.ClockSkew;
        services.AddSingleton(sp => CreateKeyRing(builder.Configuration, builder.Environment, retention, sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton(new TokenIssuerOptions(options.Issuer, options.Audience, TimeSpan.FromMinutes(options.AccessTokenMinutes)));
        services.AddSingleton<AccessTokenService>();

        // Persistence: one session factory per store this host owns.
        var primaryConnection = builder.Configuration.GetConnectionString(primaryStore.ToString())
            ?? throw new InvalidOperationException($"Missing ConnectionStrings:{primaryStore}.");
        services.AddSingleton(_ => SessionFactoryBuilder.Build(primaryStore, primaryConnection));
        if (primaryStore == StoreKind.Hub)
        {
            var vaultConnection = builder.Configuration.GetConnectionString(nameof(StoreKind.Vault))
                ?? throw new InvalidOperationException("Missing ConnectionStrings:Vault.");
            services.AddKeyedSingleton<ISessionFactory>(VaultStoreKey, (_, _) => SessionFactoryBuilder.Build(StoreKind.Vault, vaultConnection));
        }

        services.AddSingleton(sp => new NHibernateAuditTrail(sp.GetRequiredService<ISessionFactory>(), primaryStore, country, sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton<IAuditTrail>(sp => sp.GetRequiredService<NHibernateAuditTrail>());
        services.AddSingleton<IAuditQueries>(sp => sp.GetRequiredService<NHibernateAuditTrail>());
        services.AddSingleton<IAuditChainVerifier>(sp => sp.GetRequiredService<NHibernateAuditTrail>());

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<AccessTokenService>((jwt, tokens) =>
            {
                jwt.MapInboundClaims = false;
                jwt.TokenValidationParameters = tokens.CreateValidationParameters();
                jwt.Events = new JwtBearerEvents
                {
                    OnAuthenticationFailed = context => AccessDenial.AuditAsync(context.HttpContext, "authentication.rejected", "token failed validation"),
                };
            });

        return builder;
    }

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
        endpoints.MapGet("/.well-known/jwks.json", (AccessTokenService tokens) => Results.Json(tokens.GetJwks())).AllowAnonymous();
    }

    private static SigningKeyRing CreateKeyRing(ConfigurationManager configuration, IWebHostEnvironment environment, TimeSpan retention, TimeProvider timeProvider)
    {
        var pemPath = configuration["Tokens:SigningKeyPemPath"];
        if (!string.IsNullOrWhiteSpace(pemPath))
        {
            var rsa = RSA.Create();
            rsa.ImportFromPem(File.ReadAllText(pemPath));
            return new SigningKeyRing(rsa, retention, timeProvider);
        }

        // Only development and test hosts may run with a key that exists in memory only.
        if (environment.IsDevelopment() || environment.IsEnvironment("Testing"))
        {
            return SigningKeyRing.CreateEphemeral(retention, timeProvider);
        }

        throw new InvalidOperationException("Tokens:SigningKeyPemPath is required outside Development and Testing.");
    }
}
