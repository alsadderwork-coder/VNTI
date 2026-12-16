using Microsoft.AspNetCore.Mvc;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Security;
using Vnti.Infra.Services.Authorisations;
using Vnti.Infra.Services.Wallet;

namespace Vnti.Api.Main.Controllers.TenantArea;

[Route("api/countries/{countryCode}")]
[ApiController]
[CountryScoped]
[UnitOfWork]
[VntiDeployment(VntiHost.Main, StoreKind.Node)]
public sealed class PresentationsController : ControllerBase
{
    // Wallet presentations (OpenID4VP 1.0): the verifier shows the request as a QR code and polls the outcome.
    [HttpPost("presentations")]
    [RequiredPermission(Permissions.VerifyAuthorisation)]
    public async Task<IResult> Start([FromServices] SvcPresentations svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.StartAsync(user.Subject(), user.FindFirst(VntiClaims.ClaimSet)?.Value ?? ClaimSets.Carrier, ct));
    }

    [HttpGet("presentations/{id:guid}")]
    [RequiredPermission(Permissions.VerifyAuthorisation)]
    public async Task<IResult> Get([FromRoute] Guid id, [FromServices] SvcPresentations svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.GetAsync(user.Subject(), id, ct));
    }
}
