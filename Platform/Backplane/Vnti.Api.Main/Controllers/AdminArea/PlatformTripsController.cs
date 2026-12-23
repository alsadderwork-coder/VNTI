using Microsoft.AspNetCore.Mvc;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Security;
using Vnti.Infra.Services.Trips;

namespace Vnti.Api.Main.Controllers.AdminArea;

/// <summary>OP item 16: "Our travellers", the profile holders' trip clearance requests to every destination, status only.</summary>
[Route("api/platform")]
[ApiController]
[UnitOfWork]
[VntiDeployment(VntiHost.Main, StoreKind.Home)]
public sealed class PlatformTripsController : ControllerBase
{
    [HttpGet("trips")]
    [RequiredPermission(Permissions.TripsRead)]
    public async Task<IResult> List([FromQuery] string? from, [FromQuery] string? to, [FromQuery] string? destination, [FromQuery] string? status, [FromQuery] int? page, [FromQuery] int? size, [FromServices] SvcOurTravellersTrips svc, CancellationToken ct)
    {
        var user = User;
        var (items, total) = await svc.ListAsync(from, to, destination, status, page ?? 1, size ?? 25, user.Subject(), ct);
        Response.Headers["X-Total-Count"] = total.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return Results.Ok(items);
    }

    // ADR-076: the selfie of the trip's identity re-check, for the officers of the traveller's own country.
    [HttpGet("trips/{id:guid}/photo")]
    [RequiredPermission(Permissions.TripsRead)]
    public async Task<IResult> Photo([FromRoute] Guid id, [FromServices] SvcOurTravellersTrips svc, CancellationToken ct)
    {
        var (mediaType, content) = await svc.OpenPhotoAsync(id, User.Subject(), ct);
        return Results.File(content, mediaType);
    }
}
