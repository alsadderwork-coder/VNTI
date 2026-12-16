using Microsoft.AspNetCore.Mvc;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Audit;
using Vnti.Core.Services.Security;
using Vnti.Di;

namespace Vnti.Api.Main.Controllers.AdminArea;

[Route("api/platform")]
[ApiController]
[UnitOfWork]
[VntiDeployment(VntiHost.Main, StoreKind.Home)]
public sealed class PlatformAuditController : ControllerBase
{
    [HttpGet("audit/head")]
    [RequiredPermission(Permissions.AuditRead)]
    public async Task<IResult> GetHead([FromServices] ISvcAudit audit, CancellationToken ct) =>
        Results.Ok(await audit.GetHeadAsync(ct));

    [HttpGet("audit/verify")]
    [RequiredPermission(Permissions.AuditRead)]
    public async Task<IResult> Verify([FromServices] ISvcAudit audit, [FromKeyedServices(DependencyRegister.VaultStoreKey)] Vnti.Infra.Services.Audit.SvcAudit vaultAudit, CancellationToken ct) =>
        Results.Ok(new { home = await audit.VerifyAsync(ct), vault = await vaultAudit.VerifyAsync(ct) });
}
