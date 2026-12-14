using Vnti.Api.Common;
using Vnti.Api.Common.Federation;
using Vnti.Api.Hub;
using Vnti.Api.Hub.Endpoints;
using Vnti.Core.Domain.Shared;
using Vnti.Di;

// Platform Hub host: hub and vault stores, hub issuer (ADR-002). No node data and no node credentials.
var builder = WebApplication.CreateBuilder(args);
builder.AddVntiDeployment(StoreKind.Hub);
builder.AddVntiHub();

var seed = builder.Configuration.GetSection("Seed").Get<HubSeedOptions>();
if (seed is not null)
{
    builder.Services.AddSingleton(seed);
    builder.Services.AddHostedService<HubSeeder>();
}

if (builder.Configuration.GetValue<bool>("Seed:TrustMaterialFromSimulator"))
{
    builder.Services.AddHostedService<PilotTrustStoreSeeder>();
}

var app = builder.Build();
app.UseVntiForwardedHeaders(app.Configuration);
app.UseVntiProblems();
app.UseAuthentication();
app.UseRateLimiter();

app.MapVntiWellKnown();
app.MapFederationReceiver();
app.MapHubEndpoints();

await app.RunAsync();
