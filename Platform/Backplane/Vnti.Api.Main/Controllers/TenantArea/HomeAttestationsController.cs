using Microsoft.AspNetCore.Mvc;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Api.Main.Models.Node;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Security;
using Vnti.Infra.Services.Exchange;

namespace Vnti.Api.Main.Controllers.TenantArea;

[Route("api/countries/{countryCode}")]
[ApiController]
[CountryScoped]
[UnitOfWork]
[VntiDeployment(VntiHost.Main, StoreKind.Node)]
public sealed class HomeAttestationsController : ControllerBase
{
    // ADR-028: home-country attestations for this country's citizens, and the country profile.
    [HttpGet("home-attestations")]
    [RequiredPermission(Permissions.HomeAttestationDecide)]
    public async Task<IResult> List([FromQuery] bool? openOnly, [FromServices] SvcHomeAttestations svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.ListAsync(openOnly ?? true, user.Subject(), ct));
    }

    [HttpPost("home-attestations/{id:guid}/issue")]
    [RequiredPermission(Permissions.HomeAttestationDecide)]
    public async Task<IResult> Issue([FromRoute] Guid id, [FromBody] HomeAttestationIssueInput input, [FromServices] SvcHomeAttestations svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.IssueAsync(id, input, user.Subject(), ct));
    }

    [HttpPost("home-attestations/{id:guid}/refuse")]
    [RequiredPermission(Permissions.HomeAttestationDecide)]
    public async Task<IResult> Refuse([FromRoute] Guid id, [FromBody] ReasonRequest input, [FromServices] SvcHomeAttestations svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.RefuseAsync(id, input.Reason, user.Subject(), ct));
    }

    [HttpPost("home-attestations/{id:guid}/revoke")]
    [RequiredPermission(Permissions.HomeAttestationDecide)]
    public async Task<IResult> Revoke([FromRoute] Guid id, [FromBody] ReasonRequest input, [FromServices] SvcHomeAttestations svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.RevokeAsync(id, input.Reason, user.Subject(), ct));
    }
}
