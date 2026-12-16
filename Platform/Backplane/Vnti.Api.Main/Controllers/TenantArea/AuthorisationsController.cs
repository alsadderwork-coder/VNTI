using Microsoft.AspNetCore.Mvc;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Api.Main.Models.Node;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Security;
using Vnti.Infra.Services.Authorisations;
using Vnti.Infra.Services.Movement;

namespace Vnti.Api.Main.Controllers.TenantArea;

[Route("api/countries/{countryCode}")]
[ApiController]
[CountryScoped]
[UnitOfWork]
[VntiDeployment(VntiHost.Main, StoreKind.Node)]
public sealed class AuthorisationsController : ControllerBase
{
    [HttpPost("authorisations/{id:guid}/stay-extension")]
    [RequiredPermission(Permissions.AuthorisationsManage)]
    public async Task<IResult> GrantExtension([FromRoute] Guid id, [FromBody] StayExtensionRequest input, [FromServices] SvcMovement svc, CancellationToken ct)
    {
        var user = User;
        await svc.GrantExtensionAsync(id, input.Days, input.Reason, user.Subject(), ct);
        return Results.NoContent();
    }

    [HttpGet("authorisations")]
    [RequiredPermission(Permissions.AuthorisationsManage)]
    public async Task<IResult> ListPage([FromQuery] int? page, [FromQuery] int? size, [FromServices] SvcAuthorisations svc, CancellationToken ct)
    {
        var response = Response;
        var (items, total) = await svc.ListPageAsync(page ?? 1, size ?? 200, ct);
        response.Headers["X-Total-Count"] = total.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return Results.Ok(items);
    }

    [HttpPost("authorisations/{id:guid}/status")]
    [RequiredPermission(Permissions.AuthorisationsManage)]
    public async Task<IResult> ChangeStatus([FromRoute] Guid id, [FromBody] AuthorisationStatusRequest input, [FromServices] SvcAuthorisations svc, CancellationToken ct)
    {
        var user = User;
        await svc.ChangeStatusAsync(id, input.Status, user.Subject(), input.Reason, ct);
        return Results.NoContent();
    }
}
