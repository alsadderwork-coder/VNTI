using Microsoft.AspNetCore.Mvc;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Security;
using Vnti.Infra.Services.Travellers;

namespace Vnti.Api.Main.Controllers.TravellerArea;

[Route("api/traveller")]
[ApiController]
[UnitOfWork]
[VntiDeployment(VntiHost.Main, StoreKind.Home)]
public sealed class TravellerDataRightsController : ControllerBase
{
    [HttpGet("data-export")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public async Task<IResult> Export([FromServices] SvcDataRights svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.ExportAsync(user.AccountId(), ct));
    }

    [HttpGet("disclosures")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public async Task<IResult> List([FromServices] SvcDisclosureLog svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.ListAsync(user.AccountId(), ct));
    }

    [HttpGet("data-requests")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public async Task<IResult> ListDataRequests([FromServices] SvcDataRights svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.ListAsync(user.AccountId(), ct));
    }

    [HttpPost("data-requests")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public async Task<IResult> Create([FromBody] DataRequestInput input, [FromServices] SvcDataRights svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.CreateAsync(user.AccountId(), input, ct));
    }
}
