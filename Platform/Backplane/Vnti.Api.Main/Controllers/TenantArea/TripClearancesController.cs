using Microsoft.AspNetCore.Mvc;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Security;
using Vnti.Infra.Services.Trips;

namespace Vnti.Api.Main.Controllers.TenantArea;

/// <summary>OP item 16: "Coming to us", every trip clearance asked of this country (replaces the movement compliance page).</summary>
[Route("api/countries/{countryCode}")]
[ApiController]
[CountryScoped]
[UnitOfWork]
[VntiDeployment(VntiHost.Main, StoreKind.Node)]
public sealed class TripClearancesController : ControllerBase
{
    [HttpGet("trip-clearances")]
    [RequiredPermission(Permissions.ApplicationsRead)]
    public async Task<IResult> List([FromQuery] string? from, [FromQuery] string? to, [FromQuery] string? status, [FromQuery] int? page, [FromQuery] int? size, [FromServices] SvcTripClearances svc, CancellationToken ct)
    {
        var user = User;
        var (items, total) = await svc.ArrivingAsync(from, to, status, page ?? 1, size ?? 25, user.Subject(), ct);
        Response.Headers["X-Total-Count"] = total.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return Results.Ok(items);
    }

    /// <summary>ADR-093: one trip on its own page.</summary>
    [HttpGet("trip-clearances/{id:guid}")]
    [RequiredPermission(Permissions.ApplicationsRead)]
    public async Task<IResult> Get([FromRoute] Guid id, [FromServices] SvcTripPage svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.GetAsync(id, user.Subject(), user.RoleOf(), ct));
    }
}
