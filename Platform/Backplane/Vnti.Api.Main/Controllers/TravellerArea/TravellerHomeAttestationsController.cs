using Microsoft.AspNetCore.Mvc;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Api.Main.Models.Home;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Security;
using Vnti.Infra.Services.Exchange;

namespace Vnti.Api.Main.Controllers.TravellerArea;

[Route("api/traveller")]
[ApiController]
[UnitOfWork]
[VntiDeployment(VntiHost.Main, StoreKind.Home)]
public sealed class TravellerHomeAttestationsController : ControllerBase
{
    [HttpGet("home-attestations")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public async Task<IResult> Offer([FromServices] SvcHomeAttestationRequests svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(new { offer = await svc.OfferAsync(user.AccountId(), ct), requests = await svc.ListAsync(user.AccountId(), ct) });
    }

    [HttpPost("home-attestations")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public async Task<IResult> RequestAttestation([FromBody] ConsentRequest input, [FromServices] SvcHomeAttestationRequests svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.RequestAsync(user.AccountId(), input.ConsentGiven, ct));
    }
}
