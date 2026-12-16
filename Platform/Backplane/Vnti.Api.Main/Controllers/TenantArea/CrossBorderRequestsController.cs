using Microsoft.AspNetCore.Mvc;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Security;
using Vnti.Infra.Services.Exchange;

namespace Vnti.Api.Main.Controllers.TenantArea;

[Route("api/countries/{countryCode}")]
[ApiController]
[CountryScoped]
[UnitOfWork]
[VntiDeployment(VntiHost.Main, StoreKind.Node)]
public sealed class CrossBorderRequestsController : ControllerBase
{
    [HttpGet("cross-border-requests/incoming")]
    [RequiredPermission(Permissions.CrossBorderDecide)]
    public async Task<IResult> Incoming([FromQuery] bool? openOnly, [FromServices] SvcCrossBorder svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.IncomingAsync(openOnly ?? true, user.Subject(), ct));
    }

    [HttpPost("cross-border-requests/{id:guid}/decide")]
    [RequiredPermission(Permissions.CrossBorderDecide)]
    public async Task<IResult> Decide([FromRoute] Guid id, [FromBody] CrossBorderDecisionInput input, [FromServices] SvcCrossBorder svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.DecideAsync(id, input, user.Subject(), ct));
    }
}
