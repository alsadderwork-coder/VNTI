using Microsoft.AspNetCore.Mvc;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Api.Main.Models.Node;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Security;
using Vnti.Infra.Services.Authorisations;

namespace Vnti.Api.Main.Controllers.TenantArea;

[Route("api/countries/{countryCode}")]
[ApiController]
[CountryScoped]
[UnitOfWork]
[VntiDeployment(VntiHost.Main, StoreKind.Node)]
public sealed class VerifiersController : ControllerBase
{
    [HttpGet("verifiers")]
    [RequiredPermission(Permissions.VerifiersManage)]
    public async Task<IResult> List([FromServices] SvcVerification svc, CancellationToken ct) =>
        Results.Ok(await svc.ListAsync(ct));

    [HttpPost("verifiers")]
    [RequiredPermission(Permissions.VerifiersManage)]
    public async Task<IResult> Register([FromBody] VerifierRequest input, [FromServices] SvcVerification svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.RegisterAsync(input.ClientId, input.Name, input.ClaimSet, input.PublicJwk.GetRawText(), user.Subject(), ct));
    }
}
