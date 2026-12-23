using Microsoft.AspNetCore.Mvc;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Security;
using Vnti.Infra.Services.Financial;

namespace Vnti.Api.Main.Controllers.TravellerArea;

[Route("api/traveller")]
[ApiController]
[UnitOfWork]
[VntiDeployment(VntiHost.Main, StoreKind.Home)]
public sealed class TravellerFinancialController : ControllerBase
{
    [HttpGet("financial")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public async Task<IResult> List([FromServices] SvcFinancialEvidence svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.ListAsync(user.AccountId(), ct));
    }

    [HttpPost("financial/documents")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public async Task<IResult> Upload([FromBody] FinancialUpload upload, [FromServices] SvcFinancialEvidence svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.UploadAsync(user.AccountId(), upload, ct));
    }

    [HttpPost("financial/open-banking")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public async Task<IResult> ConnectOpenBanking([FromBody] OpenBankingInput input, [FromServices] SvcFinancialEvidence svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.ConnectOpenBankingAsync(user.AccountId(), input, ct));
    }

    [HttpGet("financial/{id:guid}/content")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public async Task<IResult> Open([FromRoute] Guid id, [FromServices] SvcFinancialEvidence svc, CancellationToken ct)
    {
        var (fileName, mediaType, content) = await svc.OpenAsync(User.AccountId(), id, ct);
        return Results.File(content, mediaType, fileName);
    }

    [HttpDelete("financial/{id:guid}")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public async Task<IResult> Delete([FromRoute] Guid id, [FromServices] SvcFinancialEvidence svc, CancellationToken ct)
    {
        var user = User;
        await svc.DeleteAsync(user.AccountId(), id, ct);
        return Results.NoContent();
    }
}
