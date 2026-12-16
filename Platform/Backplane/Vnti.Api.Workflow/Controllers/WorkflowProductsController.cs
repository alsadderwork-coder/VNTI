using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Security;
using Vnti.Infra.Services.Catalogue;
using Vnti.Infra.Services.Workflow;

namespace Vnti.Api.Workflow.Controllers;

[Route("api/countries/{countryCode}")]
[ApiController]
[CountryScoped]
[UnitOfWork]
[VntiDeployment(VntiHost.Main, StoreKind.Node)]
public sealed class WorkflowProductsController : ControllerBase
{
    [HttpPost("products/by-code/{code}/activate")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> SetActive([FromRoute] string code, [FromServices] SvcWorkflowLibrary svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.SetActiveAsync(code, active: true, reason: null, user.Subject(), ct));
    }

    [HttpPost("products/by-code/{code}/deactivate")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> SetActiveDeactivate([FromRoute] string code, [FromBody] ReasonedInput input, [FromServices] SvcWorkflowLibrary svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.SetActiveAsync(code, active: false, input.Reason, user.Subject(), ct));
    }

    [HttpPost("products/{id:guid}/new-version")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> NewProductVersion([FromRoute] Guid id, [FromServices] SvcWorkflowLibrary svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.NewProductVersionAsync(id, user.Subject(), ct));
    }

    [HttpPost("products/{id:guid}/clone")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> CloneProduct([FromRoute] Guid id, [FromBody] CloneInput input, [FromServices] SvcWorkflowLibrary svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.CloneProductAsync(id, input, user.Subject(), ct));
    }

    // Dry run (ADR-038 C8): a synthetic case through a version's workflow in memory; nothing is stored or sent.
    [HttpGet("products/{id:guid}/dry-run/cases")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> DryRunCases([FromRoute] Guid id, [FromServices] SvcProducts svc, CancellationToken ct) =>
        Results.Ok(await svc.DryRunCasesAsync(id, ct));

    [HttpPost("products/{id:guid}/dry-run")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> DryRun([FromRoute] Guid id, [FromBody] DryRunScript script, [FromServices] SvcProducts svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.DryRunAsync(id, script, user.Subject(), ct));
    }
}
