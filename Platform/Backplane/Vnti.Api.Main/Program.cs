using Vnti.Api.Common;
using Vnti.Api.Common.Mvc;
using Vnti.Api.Main;
using Vnti.Api.Main.Home;
using Vnti.Api.Main.Node;
using Vnti.Core.Domain.Enums;
using Vnti.Di;

// Vnti.Api.Main (ADR-044): the people-facing process of one deployment. Deployment:Role picks the country's
// traveller home service (home:CC: home and vault stores) or its National Node (node:CC: one country's cases).
// It writes cross-country messages to the outbox; Vnti.Api.Integration sends and receives them.
var builder = WebApplication.CreateBuilder(args);
var store = DeploymentOptions.PrimaryStore(builder.Configuration);
builder.AddVntiDeployment(store, VntiHost.Main);
if (store == StoreKind.Home)
{
    builder.AddVntiHome();
    var homeSeed = builder.Configuration.GetSection("Seed").Get<HomeSeedOptions>();
    if (homeSeed is not null)
    {
        builder.Services.AddSingleton(homeSeed);
        builder.Services.AddHostedService<HomeSeeder>();
    }

    if (builder.Configuration.GetValue<bool>("Seed:TrustMaterialFromSimulator"))
    {
        builder.Services.AddHostedService<PilotTrustStoreSeeder>();
    }
}
else
{
    builder.AddVntiNode();
    builder.Services.AddHostedService<CountryProfilePublisher>();
    var nodeSeed = builder.Configuration.GetSection("Seed").Get<SeedOptions>();
    if (nodeSeed is not null)
    {
        builder.Services.AddSingleton(nodeSeed);
        builder.Services.AddHostedService<NodeSeeder>();
    }
}

// ADR-045: MVC controllers in AMAN's areas; [VntiDeployment] picks those of this process and deployment kind.
builder.Services.AddVntiControllers(store, VntiHost.Main, typeof(MainApiEntryPoint).Assembly, typeof(Vnti.Api.Workflow.Controllers.WorkflowController).Assembly);

var app = builder.Build();
app.UseVntiForwardedHeaders(app.Configuration);
app.UseVntiProblems();
app.UseAuthentication();
if (store == StoreKind.Node)
{
    app.UseNodeCountryContext();
    app.UseIntegrationClientGuard();
}

app.UseRateLimiter();
app.MapVntiWellKnown();
if (store == StoreKind.Node)
{
    app.MapGet("/.well-known/credential-jwks.json", (Vnti.Infra.Services.Wallet.CredentialSigner signer) =>
        Results.Json(signer.CredentialJwks())).AllowAnonymous();
}

app.MapControllers();

await app.RunAsync();
