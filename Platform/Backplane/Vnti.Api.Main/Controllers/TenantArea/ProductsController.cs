using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Api.Main.Models.Node;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Security;
using Vnti.Infra.Services.Catalogue;

namespace Vnti.Api.Main.Controllers.TenantArea;

[Route("api/countries/{countryCode}")]
[ApiController]
[CountryScoped]
[UnitOfWork]
[VntiDeployment(VntiHost.Main, StoreKind.Node)]
public sealed class ProductsController : ControllerBase
{
    [HttpGet("products")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> List([FromServices] SvcProducts svc, CancellationToken ct) =>
        Results.Ok(await svc.ListAsync(ct));

    // ADR-040: fee breakdown with the platform fee, priced by the quote calculator.
    [HttpGet("products/fees")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> Fees([FromServices] SvcProducts svc, CancellationToken ct) =>
        Results.Ok(await svc.FeesAsync(null, ct));

    [HttpGet("products/{id:guid}/fees")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> FeesFees([FromRoute] Guid id, [FromServices] SvcProducts svc, CancellationToken ct) =>
        Results.Ok((await svc.FeesAsync(id, ct))[0]);

    [HttpPost("products")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> CreateDraft([FromBody] ProductRequest input, [FromServices] SvcProducts svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.CreateDraftAsync(input.ProductCode, input.Name, input.Definition.GetRawText(), user.Subject(), ct));
    }

    [HttpPut("products/{id:guid}")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> UpdateDraft([FromRoute] Guid id, [FromBody] ProductUpdateRequest input, [FromServices] SvcProducts svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.UpdateDraftAsync(id, input.Name, input.Definition.GetRawText(), user.Subject(), ct));
    }

    // ADR-038 C9: the submitter says what changed; the approver reads it before publishing.
    [HttpPost("products/{id:guid}/publish")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> RequestPublication([FromRoute] Guid id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] PublishRequest? input, [FromServices] SvcProducts svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.RequestPublicationAsync(id, user.Subject(), input?.ChangeNote, ct));
    }

    // FR-POL-010: synthetic cases against this version and the published one, before publication.
    [HttpPost("products/{id:guid}/simulate")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> Simulate([FromRoute] Guid id, [FromServices] SvcProducts svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.SimulateAsync(id, user.Subject(), ct));
    }

    [HttpPost("products/{id:guid}/approve")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> ApprovePublication([FromRoute] Guid id, [FromServices] SvcProducts svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.ApprovePublicationAsync(id, user.Subject(), ct));
    }

    [HttpPost("products/{id:guid}/return")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> ReturnToDraft([FromRoute] Guid id, [FromBody] ReasonRequest input, [FromServices] SvcProducts svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.ReturnToDraftAsync(id, user.Subject(), input.Reason, ct));
    }

    // Ahmad 21 Dec 2026: a draft version can be deleted; submitted and published versions stay.
    [HttpDelete("products/{id:guid}")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> DeleteDraft([FromRoute] Guid id, [FromServices] SvcProducts svc, CancellationToken ct)
    {
        var user = User;
        await svc.DeleteDraftAsync(id, user.Subject(), ct);
        return Results.NoContent();
    }

    [HttpPost("products/republish")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> RepublishAll([FromServices] SvcProducts svc, CancellationToken ct) =>
        Results.Ok(new { announced = await svc.RepublishAllAsync(ct) });
}
