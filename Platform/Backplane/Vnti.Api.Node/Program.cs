using Vnti.Api.Common;
using Vnti.Api.Common.Federation;
using Vnti.Api.Node;
using Vnti.Api.Node.Endpoints;
using Vnti.Core.Domain.Shared;
using Vnti.Di;

// National Node host: one country, one store, one issuer (ADR-002, ADR-003, ADR-020).
var builder = WebApplication.CreateBuilder(args);
builder.AddVntiDeployment(StoreKind.Node);
builder.AddVntiNode();

builder.Services.AddHostedService<CountryProfilePublisher>();

var seed = builder.Configuration.GetSection("Seed").Get<SeedOptions>();
if (seed is not null)
{
    builder.Services.AddSingleton(seed);
    builder.Services.AddHostedService<NodeSeeder>();
}

var app = builder.Build();
app.UseVntiForwardedHeaders(app.Configuration);
app.UseVntiProblems();
app.UseAuthentication();
app.UseNodeCountryContext();
app.UseIntegrationClientGuard();
app.UseRateLimiter();

app.MapVntiWellKnown();
app.MapGet("/.well-known/credential-jwks.json", (Vnti.Infra.Services.Node.CredentialSigner signer) =>
    Results.Json(signer.CredentialJwks())).AllowAnonymous();
app.MapFederationReceiver();
app.MapNodeEndpoints();
app.MapWalletIssuance();

await app.RunAsync();
