using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Api.Workflow.Models;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Core.Services.Security;
using Vnti.Infra.Services.Workflow;

namespace Vnti.Api.Workflow.Controllers;

[Route("api/countries/{countryCode}")]
[ApiController]
[CountryScoped]
[UnitOfWork]
[VntiDeployment(VntiHost.Main, StoreKind.Node)]
public sealed class CaseWorkflowController : ControllerBase
{
    // An officer signals a country-defined event that a waitForEvent step is waiting for.
    [HttpPost("applications/{id:guid}/workflow/events")]
    [RequiredPermission(Permissions.ApplicationsDecide)]
    public async Task<IResult> Signal([FromRoute] Guid id, [FromBody] WorkflowEventInput input, [FromServices] SvcWorkflowRuntime svc, CancellationToken ct)
    {
        var user = User;
        return await svc.SignalAsync(id, input.Event, user.Subject(), system: false, ct)
            ? Results.NoContent()
            : throw ServiceProblemException.Conflict("not-waiting", $"the workflow is not waiting for '{input.Event}'");
    }

    [HttpGet("applications/{id:guid}/workflow/run")]
    [RequiredPermission(Permissions.ApplicationsRead)]
    public async Task<IResult> ForApplication([FromRoute] Guid id, [FromServices] SvcWorkflowRuns svc, CancellationToken ct) =>
        await svc.ForApplicationAsync(id, ct) is { } run ? Results.Ok(await svc.GetAsync(run, ct)) : Results.NotFound();

    [HttpGet("applications/{id:guid}/workflow/actions")]
    [RequiredPermission(Permissions.ApplicationsRead)]
    public async Task<IResult> Actions([FromRoute] Guid id, [FromServices] SvcWorkflowRuntime svc, CancellationToken ct) =>
        Results.Ok(await svc.ActionsAsync(id, ct));

    [HttpPost("applications/{id:guid}/workflow/return")]
    [RequiredPermission(Permissions.WorkflowControl)]
    public async Task<IResult> ReturnToStep([FromRoute] Guid id, [FromBody] ReturnToStepInput input, [FromServices] SvcWorkflowRuntime svc, CancellationToken ct)
    {
        var user = User;
        await svc.ReturnToStepAsync(id, input, user.Subject(), ct);
        return Results.NoContent();
    }

    [HttpPost("applications/{id:guid}/workflow/terminate")]
    [RequiredPermission(Permissions.WorkflowControl)]
    public async Task<IResult> Terminate([FromRoute] Guid id, [FromBody] ReasonedInput input, [FromServices] SvcWorkflowRuntime svc, CancellationToken ct)
    {
        var user = User;
        await svc.TerminateAsync(id, input.Reason, user.Subject(), ct);
        return Results.NoContent();
    }
}
