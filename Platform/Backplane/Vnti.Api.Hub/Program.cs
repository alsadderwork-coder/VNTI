using Vnti.Core.Services.Audit;
using Vnti.Core.Services.Security;
using Vnti.Core.Domain.Shared;
using Vnti.Api.Common;
using Vnti.Di;

// Platform Hub host: hub and vault stores, hub issuer (ADR-002). No node data and no node credentials.
var builder = WebApplication.CreateBuilder(args);
builder.AddVntiDeployment(StoreKind.Hub);

var app = builder.Build();
app.UseAuthentication();

app.MapVntiWellKnown();

app.MapGet("/api/platform/audit/head", async (ISvcAudit audit, CancellationToken cancellationToken) =>
        Results.Ok(await audit.GetHeadAsync(cancellationToken)))
    .RequirePermission(Permissions.AuditRead);

await app.RunAsync();
