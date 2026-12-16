using Microsoft.AspNetCore.Mvc;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Api.Main.Models.Node;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Security;
using Vnti.Infra.Services.Movement;

namespace Vnti.Api.Main.Controllers.TenantArea;

[Route("api/countries/{countryCode}")]
[ApiController]
[CountryScoped]
[UnitOfWork]
[VntiDeployment(VntiHost.Main, StoreKind.Node)]
public sealed class MovementController : ControllerBase
{
    [HttpGet("movement/discrepancies")]
    [RequiredPermission(Permissions.ApplicationsRead)]
    public async Task<IResult> Discrepancies([FromQuery] DiscrepancyStatus? status, [FromServices] SvcMovement svc, CancellationToken ct) =>
        Results.Ok(await svc.DiscrepanciesAsync(status, ct));

    [HttpGet("movement/authorisations/{number}")]
    [RequiredPermission(Permissions.ApplicationsRead)]
    public async Task<IResult> History([FromRoute] string number, [FromServices] SvcMovement svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.HistoryAsync(number, user.Subject(), ct));
    }

    [HttpPost("movement/discrepancies/{id:guid}/review")]
    [RequiredPermission(Permissions.AuthorisationsManage)]
    public async Task<IResult> Review([FromRoute] Guid id, [FromBody] DiscrepancyReviewRequest input, [FromServices] SvcMovement svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.ReviewAsync(id, input.Establish, input.Note, user.Subject(), ct));
    }
}
