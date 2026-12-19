using Microsoft.AspNetCore.Mvc;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Api.Main.Models.Node;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Security;
using Vnti.Infra.Services.Authorisations;

namespace Vnti.Api.Main.Controllers.TenantArea;

[Route("api/countries/{countryCode}")]
[ApiController]
[CountryScoped]
[UnitOfWork]
[VntiDeployment(VntiHost.Main, StoreKind.Node)]
public sealed class AuthorisationsController : ControllerBase
{
    [HttpGet("authorisations")]
    [RequiredPermission(Permissions.AuthorisationsManage)]
    public async Task<IResult> ListPage(
        [FromQuery] string? from,
        [FromQuery] string? to,
        [FromQuery] AuthorisationStatus? status,
        [FromQuery] string? number,
        [FromQuery] string? passport,
        [FromQuery] string? name,
        [FromQuery] bool? pendingRevocation,
        [FromQuery] int? page,
        [FromQuery] int? size,
        [FromServices] SvcAuthorisations svc,
        CancellationToken ct)
    {
        var response = Response;
        var user = User;
        var (items, total) = await svc.ListPageAsync(new AuthorisationQuery(from, to, status, number, passport, name, pendingRevocation == true, page ?? 1, size ?? 200), user.Subject(), ct);
        response.Headers["X-Total-Count"] = total.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return Results.Ok(items);
    }

    /// <summary>OP item 22: the reasons this country offers for suspend, revoke and reinstate.</summary>
    [HttpGet("authorisations/reasons")]
    [RequiredPermission(Permissions.AuthorisationsManage)]
    public async Task<IResult> Reasons([FromServices] SvcAuthorisations svc, CancellationToken ct) => Results.Ok(await svc.ReasonsAsync(ct));

    /// <summary>Suspend or reinstate at once; a revocation answers 202 and waits for a second supervisor (OP item 21).</summary>
    [HttpPost("authorisations/{id:guid}/status")]
    [RequiredPermission(Permissions.AuthorisationsManage)]
    public async Task<IResult> ChangeStatus([FromRoute] Guid id, [FromBody] AuthorisationStatusRequest input, [FromServices] SvcAuthorisations svc, CancellationToken ct)
    {
        var user = User;
        var outcome = await svc.ChangeStatusAsync(id, new AuthorisationStatusInput(input.Status, input.ReasonCode, input.Note, input.SuspendedUntil), user.Subject(), ct);
        return outcome.PendingApproval ? Results.Accepted(value: outcome) : Results.Ok(outcome);
    }

    [HttpPost("authorisations/{id:guid}/revocation/approve")]
    [RequiredPermission(Permissions.AuthorisationsManage)]
    public async Task<IResult> ApproveRevocation([FromRoute] Guid id, [FromServices] SvcAuthorisations svc, CancellationToken ct)
    {
        var user = User;
        await svc.ApproveRevocationAsync(id, user.Subject(), ct);
        return Results.NoContent();
    }

    [HttpPost("authorisations/{id:guid}/revocation/cancel")]
    [RequiredPermission(Permissions.AuthorisationsManage)]
    public async Task<IResult> CancelRevocation([FromRoute] Guid id, [FromBody] RevocationCancelRequest? input, [FromServices] SvcAuthorisations svc, CancellationToken ct)
    {
        var user = User;
        await svc.CancelRevocationAsync(id, user.Subject(), input?.Note, ct);
        return Results.NoContent();
    }
}
