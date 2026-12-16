using Microsoft.AspNetCore.Mvc;
using NHibernate;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Security;
using Vnti.Infra.Services.Search;
using Vnti.Infra.Services.Search.Strategies;
using static Vnti.Api.Common.Controllers.SearchResponses;

namespace Vnti.Api.Main.Controllers.TenantArea;

[Route("api/countries/{countryCode}")]
[ApiController]
[CountryScoped]
[UnitOfWork]
[VntiDeployment(VntiHost.Main, StoreKind.Node)]
public sealed class SearchController : ControllerBase
{
    [HttpGet("search/cases")]
    [RequiredPermission(Permissions.ApplicationsRead)]
    public Task<IResult> SearchCases([FromQuery] string? q, [FromQuery] string? status, [FromQuery] string? productCode, [FromQuery] int? page, [FromQuery] int? size, [FromServices] SvcSearchIndex index, [FromServices] SearchSyncStrategyResolver strategies, CancellationToken ct)
    {
        var response = Response;
        return SearchAsync(index, strategies.All.OfType<CaseSearchStrategy>().Single(), q, Filters(("status", status), ("productCode", productCode)), "receivedAt", page, size, response, ct);
    }

    [HttpGet("search/authorisations")]
    [RequiredPermission(Permissions.ApplicationsRead)]
    public Task<IResult> SearchAuthorisations([FromQuery] string? q, [FromQuery] string? status, [FromQuery] string? productCode, [FromQuery] int? page, [FromQuery] int? size, [FromServices] SvcSearchIndex index, [FromServices] SearchSyncStrategyResolver strategies, CancellationToken ct)
    {
        var response = Response;
        return SearchAsync(index, strategies.All.OfType<AuthorisationSearchStrategy>().Single(), q, Filters(("status", status), ("productCode", productCode)), "issuedAt", page, size, response, ct);
    }

    [HttpPost("search/reindex")]
    [RequiredPermission(Permissions.SettingsManage)]
    public Task<IResult> Reindex([FromServices] SvcSearchIndex index, [FromServices] SvcSearchSeeder seeder, [FromServices] ISessionFactory sessions, CancellationToken ct) =>
        ReindexAsync(index, seeder, sessions, StoreKind.Node, ct);
}
