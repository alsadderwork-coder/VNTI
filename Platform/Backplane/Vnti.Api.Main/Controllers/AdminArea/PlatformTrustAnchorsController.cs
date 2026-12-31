using Microsoft.AspNetCore.Mvc;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Api.Main.Models.Home;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Security;
using Vnti.Infra.Services.Trust;

namespace Vnti.Api.Main.Controllers.AdminArea;

[Route("api/platform")]
[ApiController]
[UnitOfWork]
[VntiDeployment(VntiHost.Main, StoreKind.Home)]
public sealed class PlatformTrustAnchorsController : ControllerBase
{
    // CSCA trust store (FR-ID-016): one person with the permission imports, and the certificate is in use at once (ADR-097).
    [HttpGet("trust-anchors")]
    [RequiredPermission(Permissions.TrustStoreManage)]
    public async Task<IResult> List([FromServices] SvcTrustStore svc, CancellationToken ct) =>
        Results.Ok(await svc.ListAsync(ct));

    [HttpPost("trust-anchors")]
    [RequiredPermission(Permissions.TrustStoreManage)]
    public async Task<IResult> Import([FromBody] ImportTrustAnchorRequest input, [FromServices] SvcTrustStore svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.ImportAsync(input.IssuingCountry, input.Certificate, input.Source, user.Subject(), ct));
    }

    [HttpPost("trust-anchors/check")]
    [RequiredPermission(Permissions.TrustStoreManage)]
    public async Task<IResult> Check([FromBody] ImportTrustAnchorRequest input, [FromServices] SvcTrustStore svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.CheckAsync(input.IssuingCountry, input.Certificate, input.Source, user.Subject(), ct));
    }

    [HttpPost("trust-anchors/{id:guid}/approve")]
    [RequiredPermission(Permissions.TrustStoreManage)]
    public async Task<IResult> Approve([FromRoute] Guid id, [FromServices] SvcTrustStore svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.ApproveAsync(id, user.Subject(), ct));
    }

    [HttpPost("trust-anchors/{id:guid}/withdraw")]
    [RequiredPermission(Permissions.TrustStoreManage)]
    public async Task<IResult> Withdraw([FromRoute] Guid id, [FromBody] WithdrawTrustAnchorRequest input, [FromServices] SvcTrustStore svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.WithdrawAsync(id, input.Reason, user.Subject(), ct));
    }

    [HttpPost("trust-anchors/{id:guid}/crl")]
    [RequiredPermission(Permissions.TrustStoreManage)]
    public async Task<IResult> ImportCrl([FromRoute] Guid id, [FromBody] ImportCrlRequest input, [FromServices] SvcTrustStore svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.ImportCrlAsync(id, input.Crl, user.Subject(), ct));
    }
}
