using Microsoft.AspNetCore.Mvc;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Security;
using Vnti.Infra.Services.Exchange;
using Vnti.Infra.Services.Identity;

namespace Vnti.Api.Main.Controllers.TenantArea;

[Route("api/countries/{countryCode}")]
[ApiController]
[CountryScoped]
[UnitOfWork]
[VntiDeployment(VntiHost.Main, StoreKind.Node)]
public sealed class IntegrationClientsController : ControllerBase
{
    [HttpGet("integration-clients")]
    [RequiredPermission(Permissions.IntegrationClientsManage)]
    public async Task<IResult> List([FromServices] SvcIntegrationClients svc, CancellationToken ct) =>
        Results.Ok(await svc.ListAsync(ct));

    // ADR-047: the member countries without a grant yet and the permissions each kind of client may hold.
    [HttpGet("integration-clients/options")]
    [RequiredPermission(Permissions.IntegrationClientsManage)]
    public async Task<IResult> Options([FromServices] SvcIntegrationClients svc, CancellationToken ct) =>
        Results.Ok(await svc.OptionsAsync(ct));

    [HttpPost("integration-clients")]
    [RequiredPermission(Permissions.IntegrationClientsManage)]
    public async Task<IResult> Create([FromBody] IntegrationClientInput input, [FromServices] SvcIntegrationClients svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.CreateAsync(input, user.Subject(), ct));
    }

    [HttpPut("integration-clients/{id:guid}")]
    [RequiredPermission(Permissions.IntegrationClientsManage)]
    public async Task<IResult> Update([FromRoute] Guid id, [FromBody] IntegrationClientInput input, [FromServices] SvcIntegrationClients svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.UpdateAsync(id, input, user.Subject(), ct));
    }

    [HttpPost("integration-clients/{id:guid}/approve")]
    [RequiredPermission(Permissions.IntegrationClientsManage)]
    public async Task<IResult> Approve([FromRoute] Guid id, [FromServices] SvcIntegrationClients svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.ApproveAsync(id, user.Subject(), ct));
    }

    [HttpPost("integration-clients/{id:guid}/suspend")]
    [RequiredPermission(Permissions.IntegrationClientsManage)]
    public async Task<IResult> Suspend([FromRoute] Guid id, [FromBody] ReasonInput input, [FromServices] SvcIntegrationClients svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.SuspendAsync(id, input.Reason, user.Subject(), ct));
    }

    [HttpPost("integration-clients/{id:guid}/reinstate")]
    [RequiredPermission(Permissions.IntegrationClientsManage)]
    public async Task<IResult> Reinstate([FromRoute] Guid id, [FromServices] SvcIntegrationClients svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.ReinstateAsync(id, user.Subject(), ct));
    }

    [HttpPost("integration-clients/{id:guid}/rotate-secret")]
    [RequiredPermission(Permissions.IntegrationClientsManage)]
    public async Task<IResult> RotateSecret([FromRoute] Guid id, [FromServices] SvcIntegrationClients svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.RotateSecretAsync(id, user.Subject(), ct));
    }

    [HttpPost("integration-clients/{id:guid}/rotate-totp")]
    [RequiredPermission(Permissions.IntegrationClientsManage)]
    public async Task<IResult> RotateTotp([FromRoute] Guid id, [FromServices] SvcIntegrationClients svc, CancellationToken ct) =>
        Results.Ok(await svc.RotateTotpAsync(id, User.Subject(), ct));

    // ADR-047: the credentials other member countries gave this one. Stored encrypted; never returned.
    [HttpGet("partner-credentials")]
    [RequiredPermission(Permissions.IntegrationClientsManage)]
    public async Task<IResult> PartnerCredentials([FromServices] SvcPartnerAccess svc, CancellationToken ct) =>
        Results.Ok(await svc.ListAsync(ct));

    [HttpPut("partner-credentials/{member}")]
    [RequiredPermission(Permissions.IntegrationClientsManage)]
    public async Task<IResult> SavePartnerCredential([FromRoute] string member, [FromBody] PartnerCredentialInput input, [FromServices] SvcPartnerAccess svc, CancellationToken ct) =>
        Results.Ok(await svc.SaveAsync(member, input, User.Subject(), ct));

    [HttpDelete("partner-credentials/{member}")]
    [RequiredPermission(Permissions.IntegrationClientsManage)]
    public async Task<IResult> RemovePartnerCredential([FromRoute] string member, [FromServices] SvcPartnerAccess svc, CancellationToken ct)
    {
        await svc.RemoveAsync(member, User.Subject(), ct);
        return Results.NoContent();
    }
}
