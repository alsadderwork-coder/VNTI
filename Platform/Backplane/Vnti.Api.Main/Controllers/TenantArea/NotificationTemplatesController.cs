using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Security;
using Vnti.Infra.Services.Notifications;

namespace Vnti.Api.Main.Controllers.TenantArea;

[Route("api/countries/{countryCode}")]
[ApiController]
[CountryScoped]
[UnitOfWork]
[VntiDeployment(VntiHost.Main, StoreKind.Node)]
public sealed class NotificationTemplatesController : ControllerBase
{
    // Traveller notification templates (FR-NOT-002, FR-ADM-001).
    [HttpGet("notification-templates")]
    [RequiredPermission(Permissions.NotificationsManage)]
    public async Task<IResult> Catalogue([FromServices] SvcNotificationTemplates svc, CancellationToken ct) =>
        Results.Ok(await svc.CatalogueAsync(ct));

    [HttpGet("notification-templates/history")]
    [RequiredPermission(Permissions.NotificationsManage)]
    public async Task<IResult> History([FromQuery] [BindRequired] string eventKey, [FromQuery] [BindRequired] string language, [FromQuery] [BindRequired] string channel, [FromServices] SvcNotificationTemplates svc, CancellationToken ct) =>
        Results.Ok(await svc.HistoryAsync(eventKey, language, channel, ct));

    [HttpPost("notification-templates")]
    [RequiredPermission(Permissions.NotificationsManage)]
    public async Task<IResult> Save([FromBody] NotificationTemplateInput input, [FromServices] SvcNotificationTemplates svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.SaveAsync(input, user.Subject(), ct));
    }
}
