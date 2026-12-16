using Microsoft.AspNetCore.Mvc;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Api.Main.Models.Home;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Security;
using Vnti.Infra.Services.Travellers;

namespace Vnti.Api.Main.Controllers.AdminArea;

[Route("api/platform")]
[ApiController]
[UnitOfWork]
[VntiDeployment(VntiHost.Main, StoreKind.Home)]
public sealed class PlatformDataRequestsController : ControllerBase
{
    [HttpGet("data-requests")]
    [RequiredPermission(Permissions.DataRequestsDecide)]
    public async Task<IResult> ReviewList([FromQuery] bool? openOnly, [FromServices] SvcDataRights svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.ReviewListAsync(openOnly ?? true, user.Subject(), ct));
    }

    [HttpPost("data-requests/{id:guid}/decide")]
    [RequiredPermission(Permissions.DataRequestsDecide)]
    public async Task<IResult> Decide([FromRoute] Guid id, [FromBody] DecideDataRequest input, [FromServices] SvcDataRights svc, CancellationToken ct)
    {
        var user = User;
        await svc.DecideAsync(id, input.Approve, input.Note, user.Subject(), ct);
        return Results.NoContent();
    }
}
