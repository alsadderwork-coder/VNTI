using Microsoft.AspNetCore.Mvc;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Security;
using Vnti.Infra.Services.Catalogue;

namespace Vnti.Api.Main.Controllers.TenantArea;

[Route("api/countries/{countryCode}")]
[ApiController]
[CountryScoped]
[UnitOfWork]
[VntiDeployment(VntiHost.Main, StoreKind.Node)]
public sealed class LegalBasisController : ControllerBase
{
    // ADR-033 R3: the legal-basis register and what still blocks go-live.
    [HttpGet("legal-basis")]
    [RequiredPermission(Permissions.ProductsManage)]
    public IResult GetLegalBasis([FromServices] SvcProducts products) =>
        Results.Ok(products.LegalBasis());
}
