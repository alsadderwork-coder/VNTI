using Microsoft.AspNetCore.Mvc;
using NHibernate;
using Vnti.Api.Common;
using Vnti.Api.Common.Federation;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Security;
using Vnti.Infra.Services.Search;
using static Vnti.Api.Common.Controllers.SearchResponses;

namespace Vnti.Api.Main.Controllers.AdminArea;

[Route("api/platform")]
[ApiController]
[UnitOfWork]
[VntiDeployment(VntiHost.Main, StoreKind.Home)]
public sealed class PlatformSearchController : ControllerBase
{
    [HttpPost("search/reindex")]
    [RequiredPermission(Permissions.SettingsManage)]
    public Task<IResult> Reindex([FromServices] SvcSearchIndex index, [FromServices] SvcSearchSeeder seeder, [FromKeyedServices(MessageDispatcher.VaultStoreKey)] ISessionFactory vault, CancellationToken ct) =>
        ReindexAsync(index, seeder, vault, StoreKind.Vault, ct);
}
