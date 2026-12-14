using Vnti.Application.Audit;
using Vnti.Application.Security;
using Vnti.Domain.Shared;
using Vnti.Infrastructure.Web;

// National Node host: one country, one store, one issuer (ADR-002, ADR-003, ADR-020).
var builder = WebApplication.CreateBuilder(args);
builder.AddVntiDeployment(StoreKind.Node);

var app = builder.Build();
app.UseAuthentication();
app.UseNodeCountryContext();

app.MapVntiWellKnown();

var country = app.MapCountryGroup();
country.MapGet("/audit/head", async (IAuditQueries audit, CancellationToken cancellationToken) =>
        Results.Ok(await audit.GetHeadAsync(cancellationToken)))
    .RequirePermission(Permissions.AuditRead);

await app.RunAsync();
