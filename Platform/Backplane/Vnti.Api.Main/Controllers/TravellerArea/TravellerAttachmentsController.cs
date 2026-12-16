using Microsoft.AspNetCore.Mvc;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Security;
using Vnti.Infra.Services.Attachments;

namespace Vnti.Api.Main.Controllers.TravellerArea;

[Route("api/traveller")]
[ApiController]
[UnitOfWork]
[VntiDeployment(VntiHost.Main, StoreKind.Home)]
public sealed class TravellerAttachmentsController : ControllerBase
{
    // ADR-040: documents for one destination's service, sent only with that application.
    [HttpGet("attachments")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public async Task<IResult> List([FromQuery] Guid? draftId, [FromQuery] bool? sent, [FromServices] SvcAttachments svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.ListAsync(user.AccountId(), draftId, ct, sent == true));
    }

    [HttpPost("attachments")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public async Task<IResult> Upload([FromBody] AttachmentUpload upload, [FromServices] SvcAttachments svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.UploadAsync(user.AccountId(), upload, ct));
    }

    [HttpDelete("attachments/{id:guid}")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public async Task<IResult> Delete([FromRoute] Guid id, [FromServices] SvcAttachments svc, CancellationToken ct)
    {
        var user = User;
        await svc.DeleteAsync(user.AccountId(), id, ct);
        return Results.NoContent();
    }
}
