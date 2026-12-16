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
public sealed class CarrierPolicyController : ControllerBase
{
    // Carrier check service level and fallback (FR-CRE-012), published to the home.
    [HttpGet("carrier-policy")]
    [RequiredPermission(Permissions.VerifiersManage)]
    public async Task<IResult> Get([FromServices] SvcCarrierPolicy svc, CancellationToken ct) =>
        Results.Ok(await svc.GetAsync(ct));

    [HttpPost("carrier-policy")]
    [RequiredPermission(Permissions.VerifiersManage)]
    public async Task<IResult> Save([FromBody] CarrierPolicyInput input, [FromServices] SvcCarrierPolicy svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.SaveAsync(input, user.Subject(), ct));
    }
}
