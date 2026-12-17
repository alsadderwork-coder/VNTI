using Microsoft.AspNetCore.Mvc;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Security;
using Vnti.Infra.Services.Exchange;

namespace Vnti.Api.Main.Controllers.TenantArea;

[Route("api/countries/{countryCode}")]
[ApiController]
[CountryScoped]
[UnitOfWork]
[VntiDeployment(VntiHost.Main, StoreKind.Node)]
public sealed class CountryProfileController : ControllerBase
{
    [HttpGet("country-profile")]
    [RequiredPermission(Permissions.ApplicationsRead)]
    public async Task<IResult> GetCountryProfile([FromServices] SvcCountryProfile svc, CancellationToken ct) =>
        Results.Ok(await svc.CurrentAsync(ct));

    [HttpPost("country-profile/republish")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> Publish([FromServices] SvcCountryProfile svc, CancellationToken ct)
    {
        await svc.PublishAsync(ct);
        return Results.NoContent();
    }
}
