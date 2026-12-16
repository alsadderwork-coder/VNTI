using Microsoft.AspNetCore.Mvc;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Security;
using Vnti.Infra.Services.Identity;

namespace Vnti.Api.Main.Controllers.TenantArea;

[Route("api/countries/{countryCode}")]
[ApiController]
[CountryScoped]
[UnitOfWork]
[VntiDeployment(VntiHost.Main, StoreKind.Node)]
public sealed class MeController : ControllerBase
{
    [HttpGet("me")]
    [RequiredPermission(Permissions.ApplicationsRead)]
    public async Task<IResult> Get([FromServices] SvcAccountAuth svc, CancellationToken ct)
    {
        var user = User;
        return await svc.GetAsync(user.AccountId(), ct) is { } account ? Results.Ok(account) : Results.NotFound();
    }
}
