using Microsoft.AspNetCore.Mvc;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Security;
using Vnti.Infra.Services.Attachments;
using Vnti.Infra.Services.Travellers;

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

    // ADR-049: the documents the chosen services ask for, merged by requirement; one upload may serve several.
    [HttpPost("attachments/requirements")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public async Task<IResult> Requirements([FromBody] IReadOnlyList<ServiceRef> services, [FromServices] SvcAttachments svc, CancellationToken ct) =>
        Results.Ok(await svc.MergedRequirementsAsync(services, ct));

    [HttpPost("attachments")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public async Task<IResult> Upload([FromBody] AttachmentUpload upload, [FromServices] SvcAttachments svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.UploadAsync(user.AccountId(), upload, ct));
    }

    [HttpGet("attachments/{id:guid}/content")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public async Task<IResult> Open([FromRoute] Guid id, [FromServices] SvcAttachments svc, CancellationToken ct)
    {
        var (fileName, mediaType, content) = await svc.OpenAsync(User.AccountId(), id, ct);
        return Results.File(content, mediaType, fileName);
    }

    // ADR-076: the traveller sees the same passport photo and selfie the officers see.
    [HttpGet("profile/photos/{kind}")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public async Task<IResult> Photo([FromRoute] string kind, [FromServices] SvcProfile profiles, [FromServices] SvcFacePhotos photos, CancellationToken ct)
    {
        var traveller = await profiles.GetTravellerAsync(User.AccountId(), ct);
        var (mediaType, content) = await photos.OpenAsync(traveller.Id, SvcFacePhotos.CodeOf(kind), User.Subject(), purpose: null, ct);
        return Results.File(content, mediaType);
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
