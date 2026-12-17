using Microsoft.AspNetCore.Mvc;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Security;
using Vnti.Infra.Services.Trust;

namespace Vnti.Api.Main.Controllers.AdminArea;

/// <summary>
/// ADR-057: PKD sources, pulls and uploads for the CSCA trust store. All of it needs <see cref="Permissions.TrustStoreSync"/>;
/// what it brings in waits for approval by a holder of <see cref="Permissions.TrustStoreManage"/>.
/// </summary>
[Route("api/platform/pkd")]
[ApiController]
[UnitOfWork]
[VntiDeployment(VntiHost.Main, StoreKind.Home)]
public sealed class PlatformPkdController : ControllerBase
{
    [HttpGet]
    [RequiredPermission(Permissions.TrustStoreSync)]
    public async Task<IResult> Overview([FromServices] SvcPkdSync svc, CancellationToken ct) => Results.Ok(await svc.OverviewAsync(ct));

    [HttpPost("sources")]
    [RequiredPermission(Permissions.TrustStoreSync)]
    public async Task<IResult> Add([FromBody] PkdSourceInput input, [FromServices] SvcPkdSync svc, CancellationToken ct) =>
        Results.Ok(await svc.SaveSourceAsync(null, input, User.Subject(), ct));

    [HttpPut("sources/{id:guid}")]
    [RequiredPermission(Permissions.TrustStoreSync)]
    public async Task<IResult> Change([FromRoute] Guid id, [FromBody] PkdSourceInput input, [FromServices] SvcPkdSync svc, CancellationToken ct) =>
        Results.Ok(await svc.SaveSourceAsync(id, input, User.Subject(), ct));

    [HttpPost("sources/{id:guid}/delete")]
    [RequiredPermission(Permissions.TrustStoreSync)]
    public async Task<IResult> Delete([FromRoute] Guid id, [FromServices] SvcPkdSync svc, CancellationToken ct)
    {
        await svc.DeleteSourceAsync(id, User.Subject(), ct);
        return Results.NoContent();
    }

    [HttpPost("sources/{id:guid}/pull")]
    [RequiredPermission(Permissions.TrustStoreSync)]
    public async Task<IResult> Pull([FromRoute] Guid id, [FromServices] SvcPkdSync svc, CancellationToken ct) =>
        Results.Ok(await svc.PullAsync(id, User.Subject(), ct));

    /// <summary>A PKD file (master list, LDIF, PEM or DER) as base64, as the portal sends it.</summary>
    [HttpPost("uploads")]
    [RequiredPermission(Permissions.TrustStoreSync)]
    [RequestSizeLimit(100 * 1024 * 1024)]
    public async Task<IResult> Upload([FromBody] PkdUploadRequest input, [FromServices] SvcPkdSync svc, CancellationToken ct)
    {
        byte[] file;
        try
        {
            file = Convert.FromBase64String(input.Content);
        }
        catch (FormatException)
        {
            return Results.BadRequest(new { error = "content must be base64" });
        }

        return Results.Ok(await svc.UploadAsync(file, input.FileName, input.Countries, User.Subject(), ct));
    }
}

public sealed record PkdUploadRequest(string FileName, string Content, IReadOnlyList<string>? Countries);
