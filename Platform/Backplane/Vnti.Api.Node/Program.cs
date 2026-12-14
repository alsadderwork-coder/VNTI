using Vnti.Core.Services.Audit;
using Vnti.Core.Services.Security;
using Vnti.Core.Domain.Shared;
using Vnti.Api.Common;
using Vnti.Di;

// National Node host: one country, one store, one issuer (ADR-002, ADR-003, ADR-020).
var builder = WebApplication.CreateBuilder(args);
builder.AddVntiDeployment(StoreKind.Node);

var app = builder.Build();
app.UseAuthentication();
app.UseNodeCountryContext();

app.MapVntiWellKnown();

var country = app.MapCountryGroup();
country.MapGet("/audit/head", async (ISvcAudit audit, CancellationToken cancellationToken) =>
        Results.Ok(await audit.GetHeadAsync(cancellationToken)))
    .RequirePermission(Permissions.AuditRead);

await app.RunAsync();
