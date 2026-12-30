using Microsoft.AspNetCore.Mvc;
using NHibernate;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Security;
using Vnti.Infra.Services.Applications;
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
    public Task<IResult> SearchCases([FromQuery] string? q, [FromQuery] string? status, [FromQuery] string? productCode, [FromQuery] int? page, [FromQuery] int? size, [FromServices] SvcSearchIndex index, [FromServices] SearchSyncStrategyResolver strategies, [FromServices] CaseAccess access, CancellationToken ct)
    {
        RequireBothKinds(access);
        var response = Response;
        return SearchAsync(index, strategies.All.OfType<CaseSearchStrategy>().Single(), q, Filters(("status", status), ("productCode", productCode)), "receivedAt", page, size, response, ct);
    }

    [HttpGet("search/authorisations")]
    [RequiredPermission(Permissions.ApplicationsRead)]
    public Task<IResult> SearchAuthorisations([FromQuery] string? q, [FromQuery] string? status, [FromQuery] string? productCode, [FromQuery] int? page, [FromQuery] int? size, [FromServices] SvcSearchIndex index, [FromServices] SearchSyncStrategyResolver strategies, [FromServices] CaseAccess access, CancellationToken ct)
    {
        RequireBothKinds(access);
        var response = Response;
        return SearchAsync(index, strategies.All.OfType<AuthorisationSearchStrategy>().Single(), q, Filters(("status", status), ("productCode", productCode)), "issuedAt", page, size, response, ct);
    }

    /// <summary>ADR-095: the index does not know the kind of a case, so it answers only people who may see both kinds.</summary>
    private static void RequireBothKinds(CaseAccess access)
    {
        if (!access.SeesAll)
        {
            throw Vnti.Core.Services.ServiceProblemException.Forbidden("case-kind", "this search covers all cases; use the list of the cases you may see");
        }
    }

    [HttpPost("search/reindex")]
    [RequiredPermission(Permissions.SettingsManage)]
    public Task<IResult> Reindex([FromServices] SvcSearchIndex index, [FromServices] SvcSearchSeeder seeder, [FromServices] ISessionFactory sessions, CancellationToken ct) =>
        ReindexAsync(index, seeder, sessions, StoreKind.Node, ct);
}
