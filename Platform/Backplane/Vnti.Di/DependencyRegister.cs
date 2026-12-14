using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NHibernate;
using Vnti.Api.Common;
using Vnti.Core.Domain.Shared;
using Vnti.Core.Services.Audit;
using Vnti.Core.Services.Security;
using Vnti.Infra.Audit;
using Vnti.Infra.Persistence;
using Vnti.Infra.Security.Tokens;

namespace Vnti.Di;

/// <summary>Composition root shared by the hub and node API hosts (AMAN Aman.Di convention).</summary>
public static class DependencyRegister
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
        services.AddSingleton<SvcAccessToken>();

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

        services.AddSingleton(sp => new SvcAudit(sp.GetRequiredService<ISessionFactory>(), primaryStore, country, sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton<ISvcAudit>(sp => sp.GetRequiredService<SvcAudit>());

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<SvcAccessToken>((jwt, tokens) =>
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
