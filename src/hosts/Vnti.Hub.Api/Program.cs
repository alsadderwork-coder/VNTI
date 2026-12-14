using Vnti.Application.Audit;
using Vnti.Application.Security;
using Vnti.Domain.Shared;
using Vnti.Infrastructure.Web;

// Platform Hub host: hub and vault stores, hub issuer (ADR-002). No node data and no node credentials.
var builder = WebApplication.CreateBuilder(args);
builder.AddVntiDeployment(StoreKind.Hub);

var app = builder.Build();
app.UseAuthentication();

app.MapVntiWellKnown();

app.MapGet("/api/platform/audit/head", async (IAuditQueries audit, CancellationToken cancellationToken) =>
        Results.Ok(await audit.GetHeadAsync(cancellationToken)))
    .RequirePermission(Permissions.AuditRead);

await app.RunAsync();
