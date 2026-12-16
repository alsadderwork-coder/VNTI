using Vnti.Api.Common;
using Vnti.Api.Common.Mvc;
using Vnti.Api.Integration;
using Vnti.Core.Domain.Enums;
using Vnti.Di;

// Vnti.Api.Integration (ADR-044): the only door of one deployment (home:CC or node:CC, by Deployment:Role) to
// other countries and outside systems. It receives and verifies signed federation envelopes, sends the outbox,
// publishes the member list and takes provider callbacks and movement feeds. No traveller or officer route.
var builder = WebApplication.CreateBuilder(args);
var store = DeploymentOptions.PrimaryStore(builder.Configuration);
builder.AddVntiDeployment(store, VntiHost.Integration);
if (store == StoreKind.Home)
{
    builder.AddVntiHome();
}
else
{
    builder.AddVntiNode();
}

// ADR-045: federation, provider callbacks and feeds are MVC controllers; [VntiDeployment] picks this process's.
builder.Services.AddVntiControllers(store, VntiHost.Integration, typeof(IntegrationApiEntryPoint).Assembly, typeof(Vnti.Api.Workflow.Controllers.WorkflowController).Assembly);

var app = builder.Build();
app.UseVntiForwardedHeaders(app.Configuration);
app.UseVntiProblems();
app.UseAuthentication();
app.UseRateLimiter();

app.MapVntiWellKnown();
app.MapControllers();

await app.RunAsync();
