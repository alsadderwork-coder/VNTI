using Microsoft.AspNetCore.Mvc;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Security;
using Vnti.Infra.Services.Applications;

namespace Vnti.Api.Main.Controllers.TenantArea;

[Route("api/countries/{countryCode}")]
[ApiController]
[CountryScoped]
[UnitOfWork]
[VntiDeployment(VntiHost.Main, StoreKind.Node)]
public sealed class RetentionController : ControllerBase
{
    // Retention (FR-AUD-004): the destination's policy, and legal holds on individual cases.
    [HttpGet("retention")]
    [RequiredPermission(Permissions.ReportsRead)]
    public async Task<IResult> Policy([FromServices] SvcCaseRetention svc, CancellationToken ct) =>
        Results.Ok(await svc.PolicyAsync(ct));
}
