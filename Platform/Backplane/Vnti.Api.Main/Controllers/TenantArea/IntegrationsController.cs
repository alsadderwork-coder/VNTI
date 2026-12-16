using Microsoft.AspNetCore.Mvc;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Api.Main.Models.Node;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Security;
using Vnti.Infra.Services.Integrations;

namespace Vnti.Api.Main.Controllers.TenantArea;

[Route("api/countries/{countryCode}")]
[ApiController]
[CountryScoped]
[UnitOfWork]
[VntiDeployment(VntiHost.Main, StoreKind.Node)]
public sealed class IntegrationsController : ControllerBase
{
    // Integration adapter declarations of this node (FR-INT-003): what leaves the country, where, and for how long.
    [HttpGet("integrations")]
    [RequiredPermission(Permissions.ReportsRead)]
    public IResult GetIntegrations([FromServices] Vnti.Infra.Integration.AdapterRegistry adapters) =>
        Results.Ok(adapters.Declarations);

    // FR-ADM-001: adapter settings from the portal, applied only after a second administrator approves.
    [HttpGet("integrations/settings")]
    [RequiredPermission(Permissions.IntegrationsManage)]
    public async Task<IResult> List([FromServices] SvcAdapterSettings svc, CancellationToken ct) =>
        Results.Ok(await svc.ListAsync(ct));

    [HttpPost("integrations/{adapterId}/settings")]
    [RequiredPermission(Permissions.IntegrationsManage)]
    public async Task<IResult> Propose([FromRoute] string adapterId, [FromBody] AdapterSettingInput input, [FromServices] SvcAdapterSettings svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.ProposeAsync(adapterId, input, user.Subject(), ct));
    }

    [HttpPost("integrations/settings/{changeId:guid}/decide")]
    [RequiredPermission(Permissions.IntegrationsManage)]
    public async Task<IResult> Decide([FromRoute] Guid changeId, [FromBody] AdapterDecisionInput input, [FromServices] SvcAdapterSettings svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.DecideAsync(changeId, input.Approve, input.Note, user.Subject(), ct));
    }

    // FR-INT-007: health of each outbound adapter of this deployment, from recorded call outcomes.
    [HttpGet("integrations/health")]
    [RequiredPermission(Permissions.ReportsRead)]
    public async Task<IResult> Read([FromServices] Vnti.Infra.Integration.AdapterRegistry adapters, [FromServices] Vnti.Infra.Integration.AdapterHealthRecorder health, CancellationToken ct) =>
        Results.Ok(await health.ReadAsync(adapters.Declarations.Where(d => d.Direction == "outbound").Select(d => d.Id), ct));
}
