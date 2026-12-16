using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Core.Domain.Enums;
using Vnti.Infra.Services.Movement;
using static Vnti.Api.Integration.Controllers.FeedReader;

namespace Vnti.Api.Integration.Controllers;

[ApiController]
[VntiDeployment(VntiHost.Integration, StoreKind.Node)]
public sealed class MovementFeedController : ControllerBase
{
    // Movement feeds (FR-MOV): border system, carrier API and PNR, authenticated by HMAC signature.
    [HttpPost("/movement/v1/border-events")]
    [AllowAnonymous]
    [UnitOfWork]
    public Task<IResult> BorderEvents([FromServices] SvcMovement svc, CancellationToken ct)
    {
        var http = HttpContext;
        return MovementFeedAsync<BorderEventInput>(http, svc, "movement.border-feed-rejected", svc.IngestBorderEventsAsync, ct);
    }

    [HttpPost("/movement/v1/airline-events")]
    [AllowAnonymous]
    [UnitOfWork]
    public Task<IResult> AirlineEvents([FromServices] SvcMovement svc, CancellationToken ct)
    {
        var http = HttpContext;
        return MovementFeedAsync<AirlineEventInput>(http, svc, "movement.carrier-feed-rejected", svc.IngestAirlineEventsAsync, ct);
    }

    [HttpPost("/movement/v1/bookings")]
    [AllowAnonymous]
    [UnitOfWork]
    public Task<IResult> Bookings([FromServices] SvcMovement svc, CancellationToken ct)
    {
        var http = HttpContext;
        return MovementFeedAsync<BookingInput>(http, svc, "movement.pnr-feed-rejected", svc.IngestBookingsAsync, ct);
    }
}
