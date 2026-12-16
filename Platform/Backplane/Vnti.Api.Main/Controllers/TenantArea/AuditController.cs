using Microsoft.AspNetCore.Mvc;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Audit;
using Vnti.Core.Services.Security;

namespace Vnti.Api.Main.Controllers.TenantArea;

[Route("api/countries/{countryCode}")]
[ApiController]
[CountryScoped]
[UnitOfWork]
[VntiDeployment(VntiHost.Main, StoreKind.Node)]
public sealed class AuditController : ControllerBase
{
    [HttpGet("audit/head")]
    [RequiredPermission(Permissions.AuditRead)]
    public async Task<IResult> GetHead([FromServices] ISvcAudit audit, CancellationToken ct) =>
        Results.Ok(await audit.GetHeadAsync(ct));

    [HttpGet("audit/verify")]
    [RequiredPermission(Permissions.AuditRead)]
    public async Task<IResult> Verify([FromServices] ISvcAudit audit, CancellationToken ct) =>
        Results.Ok(await audit.VerifyAsync(ct));
}
