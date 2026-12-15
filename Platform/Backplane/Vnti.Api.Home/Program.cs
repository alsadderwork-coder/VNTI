using Vnti.Api.Common;
using Vnti.Api.Common.Federation;
using Vnti.Api.Home;
using Vnti.Api.Home.Endpoints;
using Vnti.Core.Domain.Shared;
using Vnti.Di;

// Platform Home host: home and vault stores, home issuer (ADR-002). No node data and no node credentials.
var builder = WebApplication.CreateBuilder(args);
builder.AddVntiDeployment(StoreKind.Home);
builder.AddVntiHome();

var seed = builder.Configuration.GetSection("Seed").Get<HomeSeedOptions>();
if (seed is not null)
{
    builder.Services.AddSingleton(seed);
    builder.Services.AddHostedService<HomeSeeder>();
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
app.MapHomeEndpoints();

await app.RunAsync();
