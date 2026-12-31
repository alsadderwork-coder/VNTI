using Microsoft.AspNetCore.Mvc;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Security;
using Vnti.Infra.Services.Notifications;

namespace Vnti.Api.Main.Controllers.TenantArea;

/// <summary>ADR-071: messages workflow Notification steps left for the signed-in officer.</summary>
[Route("api/countries/{countryCode}")]
[ApiController]
[CountryScoped]
[UnitOfWork]
[VntiDeployment(VntiHost.Main, StoreKind.Node)]
public sealed class StaffNotificationsController : ControllerBase
{
    [HttpGet("staff-notifications")]
    [RequiredPermission(Permissions.ApplicationsRead, Or = Permissions.ProfilesTrustStore)]
    public async Task<IResult> Mine([FromServices] SvcStaffNotifications svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.MineAsync(user.Subject(), ct));
    }

    [HttpPost("staff-notifications/{id:guid}/read")]
    [RequiredPermission(Permissions.ApplicationsRead, Or = Permissions.ProfilesTrustStore)]
    public async Task<IResult> Read([FromRoute] Guid id, [FromServices] SvcStaffNotifications svc, CancellationToken ct)
    {
        var user = User;
        await svc.MarkReadAsync(id, user.Subject(), ct);
        return Results.NoContent();
    }

    [HttpPost("staff-notifications/read")]
    [RequiredPermission(Permissions.ApplicationsRead, Or = Permissions.ProfilesTrustStore)]
    public async Task<IResult> ReadAll([FromServices] SvcStaffNotifications svc, CancellationToken ct)
    {
        var user = User;
        await svc.MarkAllReadAsync(user.Subject(), ct);
        return Results.NoContent();
    }
}
