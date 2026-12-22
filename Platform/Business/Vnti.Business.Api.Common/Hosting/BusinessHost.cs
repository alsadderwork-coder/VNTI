using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Vnti.Business.Api.Common.Adapters;
using Vnti.Business.Api.Common.Services;

namespace Vnti.Business.Api.Common.Hosting;

/// <summary>
/// Composition of a country's Business host (ADR-044), as AMAN's Business hosts: a gRPC server, internal to the country's
/// network, serving both of the country's deployments. Its Program is one line: <c>await BusinessHost.RunAsync(args, new JamaicaIntegrations());</c>
/// </summary>
public static class BusinessHost
{
    public static async Task RunAsync(string[] args, ICountryIntegrations country)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.AddVntiBusiness(country);
        var app = builder.Build();
        app.MapVntiBusiness();
        await app.RunAsync();
    }

    public static WebApplicationBuilder AddVntiBusiness(this WebApplicationBuilder builder, ICountryIntegrations country)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(country);
        var apiKey = builder.Configuration["Business:ApiKey"];
        if (string.IsNullOrEmpty(apiKey) && !(builder.Environment.IsDevelopment() || builder.Environment.IsEnvironment("Testing")))
        {
            throw new InvalidOperationException("Business:ApiKey is required outside Development: every call must carry the country's business key.");
        }

        var services = builder.Services;
        services.AddSingleton(new BusinessHostOptions(country.Country.ToUpperInvariant(), apiKey));
        services.AddGrpc(grpc =>
        {
            grpc.Interceptors.Add<BusinessCallInterceptor>();
            grpc.MaxReceiveMessageSize = 16 * 1024 * 1024; // financial documents
        });

        foreach (var deployment in new[] { CountryDeployment.Node, CountryDeployment.Home })
        {
            var integrations = new CountryIntegrationBuilder(services, builder.Configuration, country.Country.ToUpperInvariant(), deployment);
            DefaultAdapters.Register(integrations);
            country.Register(integrations);
            FaceCaptureRouter.Register(integrations); // ADR-075: real captures, in front of the country's KYC adapter
        }

        // gRPC over cleartext HTTP/2 inside the country's network (TLS or the cluster mesh in production).
        builder.WebHost.ConfigureKestrel(kestrel => kestrel.ConfigureEndpointDefaults(endpoint => endpoint.Protocols = HttpProtocols.Http2));
        return builder;
    }

    public static WebApplication MapVntiBusiness(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        app.MapGrpcService<ScreeningService>();
        app.MapGrpcService<SltdService>();
        app.MapGrpcService<BorderSystemService>();
        app.MapGrpcService<NationalAuthorisationService>();
        app.MapGrpcService<IdentitySessionService>();
        app.MapGrpcService<PaymentService>();
        app.MapGrpcService<IdentityVerificationService>();
        app.MapGrpcService<NotificationService>();
        app.MapGrpcService<FinancialEvidenceService>();
        app.MapGrpcService<CardPrintService>();
        app.MapGrpcService<ResidencePermitService>();
        return app;
    }
}
