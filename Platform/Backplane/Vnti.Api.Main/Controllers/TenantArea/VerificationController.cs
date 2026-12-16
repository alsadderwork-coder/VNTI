using Microsoft.AspNetCore.Mvc;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Security;
using Vnti.Infra.Services.Authorisations;

namespace Vnti.Api.Main.Controllers.TenantArea;

[Route("api/countries/{countryCode}")]
[ApiController]
[CountryScoped]
[UnitOfWork]
[VntiDeployment(VntiHost.Main, StoreKind.Node)]
public sealed class VerificationController : ControllerBase
{
    [HttpPost("verification/check")]
    [RequiredPermission(Permissions.VerifyAuthorisation)]
    public async Task<IResult> Check([FromBody] VerificationRequest input, [FromServices] SvcVerification svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.CheckAsync(user.Subject(), user.FindFirst(VntiClaims.ClaimSet)?.Value ?? ClaimSets.Carrier, input, ct));
    }
}
