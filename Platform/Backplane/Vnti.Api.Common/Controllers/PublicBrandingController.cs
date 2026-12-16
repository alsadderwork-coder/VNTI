using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Core.Domain.Enums;
using Vnti.Infra.Services.Settings;

namespace Vnti.Api.Common.Controllers;

[ApiController]
[VntiDeployment(VntiHost.Main, StoreKind.Home)]
[VntiDeployment(VntiHost.Main, StoreKind.Node)]
public sealed class PublicBrandingController : ControllerBase
{
    [HttpGet("/settings/v1/branding")]
    [AllowAnonymous]
    [UnitOfWork]
    public async Task<IResult> Active([FromServices] SvcCountrySettings svc, CancellationToken ct)
    {
        var (body, version) = await svc.ActiveAsync(ct);
        return Results.Ok(new { version, branding = body.Branding });
    }
}
