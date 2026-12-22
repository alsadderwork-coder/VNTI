using Microsoft.AspNetCore.Mvc;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Security;
using Vnti.Infra.Services.Trips;

namespace Vnti.Api.Main.Controllers.TravellerArea;

[Route("api/traveller")]
[ApiController]
[UnitOfWork]
[VntiDeployment(VntiHost.Main, StoreKind.Home)]
public sealed class TravellerTripsController : ControllerBase
{
    // ADR-041: trips the traveller declares (no mailbox access) and the destination's pre-travel answer.
    [HttpGet("trips")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public async Task<IResult> List([FromServices] SvcTrips svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.ListAsync(user.AccountId(), ct));
    }

    // ADR-063: the granted authorisations a trip clearance can be asked under, with each destination's window and purposes.
    [HttpGet("trips/options")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public async Task<IResult> Options([FromServices] SvcTrips svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.OptionsAsync(user.AccountId(), ct));
    }

    [HttpPost("trips")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public async Task<IResult> Declare([FromBody] TripInput input, [FromServices] SvcTrips svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.DeclareAsync(user.AccountId(), input, ct));
    }

    [HttpDelete("trips/{id:guid}")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public async Task<IResult> Cancel([FromRoute] Guid id, [FromServices] SvcTrips svc, CancellationToken ct)
    {
        var user = User;
        await svc.CancelAsync(user.AccountId(), id, ct);
        return Results.NoContent();
    }

    // ADR-074: entry rights (the destination's own visa through its eVisa system) asked for at trip time.
    [HttpGet("entry-rights")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public async Task<IResult> EntryRights([FromServices] SvcTravellerEntryRights svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.ListAsync(user.AccountId(), ct));
    }

    [HttpPost("entry-rights")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public async Task<IResult> RequestEntryRight([FromBody] EntryRightRequestInput input, [FromServices] SvcTravellerEntryRights svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.RequestAsync(user.AccountId(), input.DraftId, input.TypeCode, ct));
    }
}

public sealed record EntryRightRequestInput(Guid DraftId, string TypeCode);
