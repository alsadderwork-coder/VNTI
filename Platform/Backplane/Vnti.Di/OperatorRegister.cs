using System.Security.Cryptography;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NHibernate;
using NHibernate.Linq;
using Vnti.Api.Common;
using Vnti.Api.Common.Operator;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Audit;
using Vnti.Core.Services.Providers;
using Vnti.Core.Services.Security;
using Vnti.Infra.Integration.Operator;
using Vnti.Infra.NHibernate;
using Vnti.Infra.Security;
using Vnti.Infra.Security.Tokens;
using Vnti.Infra.Services.Audit;
using Vnti.Infra.Services.Identity;
using Vnti.Infra.Services.Operator;

namespace Vnti.Di;

/// <summary>
/// ADR-073: the operator service (Vnti.Api.Operator). It belongs to no country: its own database (StoreKind.Operator),
/// its own staff accounts (AccountKind.Platform), the operator's merchant account at its payment provider, and the key
/// that signs the shared traveller home page content. It holds no traveller profile data.
/// </summary>
public static class OperatorRegister
{
    public static WebApplicationBuilder AddVntiOperator(this WebApplicationBuilder builder)
    {
        var configuration = builder.Configuration;
        var environment = builder.Environment;
        var services = builder.Services;
        var settings = configuration.GetSection(OperatorSettings.Section).Get<OperatorSettings>() ?? new OperatorSettings();
        var issuer = configuration["Operator:Issuer"] ?? "https://operator.vnti.local";
        var audience = configuration["Operator:Audience"] ?? "vnti-operator";
        var minutes = configuration.GetValue("Operator:AccessTokenMinutes", 10);
        if (string.IsNullOrWhiteSpace(settings.ProviderWebhookSecret) && !environment.IsEnvironment("Testing"))
        {
            throw new InvalidOperationException("Operator:ProviderWebhookSecret is required: the operator's payment provider signs its events with it.");
        }

        services.AddSingleton(settings);
        services.AddSingleton(TimeProvider.System);
        services.AddHttpContextAccessor();
        services.AddProblemDetails();
        services.AddHealthChecks();

        // Persistence: the operator database only.
        var connection = configuration.GetConnectionString(nameof(StoreKind.Operator)) ?? throw new InvalidOperationException("Missing ConnectionStrings:Operator.");
        services.AddSingleton(_ => SessionFactoryBuilder.Build(StoreKind.Operator, connection, false));
        services.AddScoped(sp => new UnitOfWork(sp.GetRequiredService<ISessionFactory>()));
        services.AddSingleton(sp => new SvcAudit(sp.GetRequiredService<ISessionFactory>(), StoreKind.Operator, null, sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton<ISvcAudit>(sp => sp.GetRequiredService<SvcAudit>());

        // Staff sign-in: RS256 access tokens, as every other service.
        var retention = TimeSpan.FromMinutes(minutes) + TokenIssuerOptions.ClockSkew;
        services.AddSingleton(sp => DependencyRegister.CreateKeyRing(configuration["Tokens:SigningKeyPemPath"], environment, retention, sp.GetRequiredService<TimeProvider>(), allowEphemeralInDevelopment: true));
        services.AddSingleton(new TokenIssuerOptions(issuer, audience, TimeSpan.FromMinutes(minutes)));
        services.AddSingleton<SvcAccessToken>();
        services.AddSingleton(new PasswordHasher(configuration.GetValue("Security:PasswordIterations", PasswordHasher.DefaultIterations)));
        services.AddScoped<SvcAccountAuth>();
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<SvcAccessToken>((jwt, tokens) =>
            {
                jwt.MapInboundClaims = false;
                jwt.TokenValidationParameters = tokens.CreateValidationParameters();
            });
        services.AddRateLimiter(limiter =>
        {
            limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            limiter.AddPolicy(DependencyRegister.SignInRateLimit, context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = configuration.GetValue("Security:SignInPerMinute", 20), Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
        });

        // The shared content signing key (ES256). Ephemeral only in Development and Testing.
        services.AddSingleton(_ => new OperatorContentKey(LoadContentKey(settings.ContentKeyPath, environment)));

        // The operator's own payment provider: the simulator's SimPay with the operator merchant (synthetic).
        services.AddHttpClient<SimPayOperatorProvider>(http =>
        {
            http.BaseAddress = new Uri(settings.ProviderBaseUrl.TrimEnd('/') + "/");
            http.Timeout = TimeSpan.FromSeconds(15);
        });
        services.AddTransient<IPaymentProvider>(sp => ActivatorUtilities.CreateInstance<SimPayOperatorProvider>(sp,
            sp.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(SimPayOperatorProvider)), settings.Merchant));
        services.AddScoped<SvcOperatorPayments>();
        services.AddScoped<SvcOperatorSettlement>();
        services.AddScoped<SvcSharedContent>();

        // Forwards applied provider events to the nodes, signed per country.
        services.AddHttpClient(OperatorEventForwarder.Client, http => http.Timeout = TimeSpan.FromSeconds(10));
        services.AddSingleton<OperatorEventForwarder>();
        if (configuration.GetValue("Operator:ForwardEvents", true))
        {
            services.AddHostedService(sp => sp.GetRequiredService<OperatorEventForwarder>());
        }

        services.AddHostedService<OperatorAccountSeeder>();
        return builder;
    }

    private static ECDsa LoadContentKey(string? path, IHostEnvironment environment)
    {
        var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        if (!string.IsNullOrWhiteSpace(path))
        {
            key.ImportFromPem(File.ReadAllText(path));
            return key;
        }

        return environment.IsDevelopment() || environment.IsEnvironment("Testing")
            ? key
            : throw new InvalidOperationException("Operator:ContentKeyPath is required: the key that signs the shared traveller home page content.");
    }
}

/// <summary>
/// Creates the operator staff accounts named under Operator:Accounts (email, password, role, name) when they do not
/// exist,. There is no account
/// management page yet (ADR-073 open item O43).
/// </summary>
public sealed partial class OperatorAccountSeeder(IServiceScopeFactory scopes, IConfiguration configuration, ILogger<OperatorAccountSeeder> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var accounts = configuration.GetSection("Operator:Accounts").Get<List<OperatorAccountSeed>>() ?? [];
        if (accounts.Count == 0)
        {
            return;
        }

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await SeedAsync(accounts, cancellationToken);
                return;
            }
            catch (Exception e) when (attempt < 10 && e is not OperationCanceledException)
            {
                LogRetry(logger, e);
                await Task.Delay(TimeSpan.FromSeconds(3), cancellationToken);
            }
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    private async Task SeedAsync(List<OperatorAccountSeed> accounts, CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<UnitOfWork>();
        var auth = scope.ServiceProvider.GetRequiredService<SvcAccountAuth>();
        foreach (var seed in accounts.Where(a => !string.IsNullOrWhiteSpace(a.Email) && !string.IsNullOrWhiteSpace(a.Password)))
        {
            if (!Roles.Operator.Contains(seed.Role))
            {
                throw new InvalidOperationException($"Operator:Accounts: unknown operator role '{seed.Role}'.");
            }

            var email = SvcAccountAuth.NormaliseEmail(seed.Email);
            if (await unitOfWork.Session.Query<Vnti.Core.Domain.Entities.UserAccount>().AnyAsync(a => a.Email == email, cancellationToken))
            {
                continue;
            }

            await auth.CreateAsync(AccountKind.Platform, email, seed.Password!, seed.Role, seed.DisplayName ?? email, null, emailVerified: true, cancellationToken);
        }

        await unitOfWork.CommitAsync(cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Seeding operator accounts failed; retrying.")]
    private static partial void LogRetry(ILogger logger, Exception exception);
}

public sealed class OperatorAccountSeed
{
    public string? Email { get; set; }
    public string? Password { get; set; }
    public string Role { get; set; } = Roles.OperatorAdmin;
    public string? DisplayName { get; set; }
}
