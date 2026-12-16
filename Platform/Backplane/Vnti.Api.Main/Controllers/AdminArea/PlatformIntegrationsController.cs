using Microsoft.AspNetCore.Mvc;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Security;

namespace Vnti.Api.Main.Controllers.AdminArea;

[Route("api/platform")]
[ApiController]
[UnitOfWork]
[VntiDeployment(VntiHost.Main, StoreKind.Home)]
public sealed class PlatformIntegrationsController : ControllerBase
{
    // Integration adapter declarations of this deployment (FR-INT-003).
    [HttpGet("integrations")]
    [RequiredPermission(Permissions.PlatformStaff)]
    public IResult GetIntegrations([FromServices] Vnti.Infra.Integration.AdapterRegistry adapters) =>
        Results.Ok(adapters.Declarations);

    // FR-INT-007: health of each outbound adapter of this deployment, from recorded call outcomes.
    [HttpGet("integrations/health")]
    [RequiredPermission(Permissions.PlatformStaff)]
    public async Task<IResult> Read([FromServices] Vnti.Infra.Integration.AdapterRegistry adapters, [FromServices] Vnti.Infra.Integration.AdapterHealthRecorder health, CancellationToken ct) =>
        Results.Ok(await health.ReadAsync(adapters.Declarations.Where(d => d.Direction == "outbound").Select(d => d.Id), ct));
}
