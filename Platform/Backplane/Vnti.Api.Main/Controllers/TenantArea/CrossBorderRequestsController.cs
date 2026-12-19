using Microsoft.AspNetCore.Mvc;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Security;
using Vnti.Infra.Services.Exchange;

namespace Vnti.Api.Main.Controllers.TenantArea;

[Route("api/countries/{countryCode}")]
[ApiController]
[CountryScoped]
[UnitOfWork]
[VntiDeployment(VntiHost.Main, StoreKind.Node)]
public sealed class CrossBorderRequestsController : ControllerBase
{
    // OP item 17: the Incoming tab (requests other members made of this country). openOnly keeps the earlier call working.
    [HttpGet("cross-border-requests/incoming")]
    [RequiredPermission(Permissions.CrossBorderDecide)]
    public Task<IResult> Incoming([FromQuery] bool? openOnly, [FromQuery] string? from, [FromQuery] string? to, [FromQuery] CrossBorderStatus? status, [FromQuery] int? page, [FromQuery] int? size, [FromServices] SvcCrossBorder svc, CancellationToken ct) =>
        ListAsync(CrossBorderDirection.Incoming, from, to, status ?? (openOnly ?? true ? CrossBorderStatus.Pending : null), null, page, size, svc, ct);

    // OP item 17: the Outgoing tab (this country's requests and their answers); application= narrows it to one case.
    [HttpGet("cross-border-requests/outgoing")]
    [RequiredPermission(Permissions.CrossBorderRequest)]
    public Task<IResult> Outgoing([FromQuery] string? from, [FromQuery] string? to, [FromQuery] CrossBorderStatus? status, [FromQuery] string? application, [FromQuery] int? page, [FromQuery] int? size, [FromServices] SvcCrossBorder svc, CancellationToken ct) =>
        ListAsync(CrossBorderDirection.Outgoing, from, to, status, application, page, size, svc, ct);

    [HttpGet("cross-border-requests/options")]
    [RequiredPermission(Permissions.CrossBorderRequest)]
    public async Task<IResult> Options([FromServices] SvcCrossBorder svc, CancellationToken ct) => Results.Ok(await svc.OptionsAsync(ct));

    // OP items 13, 19: a new request, made from the Country requests page, sent directly to the member asked.
    [HttpPost("cross-border-requests")]
    [RequiredPermission(Permissions.CrossBorderRequest)]
    public async Task<IResult> Create([FromBody] CountryRequestInput input, [FromServices] SvcCrossBorder svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.RequestAsync(input, user.Subject(), ct));
    }

    private async Task<IResult> ListAsync(CrossBorderDirection direction, string? from, string? to, CrossBorderStatus? status, string? application, int? page, int? size, SvcCrossBorder svc, CancellationToken ct)
    {
        var user = User;
        var (items, total) = await svc.ListAsync(new CountryRequestQuery(direction, from, to, status, application, page ?? 1, size ?? 25), user.Subject(), ct);
        Response.Headers["X-Total-Count"] = total.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return Results.Ok(items);
    }

    [HttpPost("cross-border-requests/{id:guid}/decide")]
    [RequiredPermission(Permissions.CrossBorderDecide)]
    public async Task<IResult> Decide([FromRoute] Guid id, [FromBody] CrossBorderDecisionInput input, [FromServices] SvcCrossBorder svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.DecideAsync(id, input, user.Subject(), ct));
    }

    // O38: the provider asks the requester to clarify before deciding.
    [HttpPost("cross-border-requests/{id:guid}/clarification")]
    [RequiredPermission(Permissions.CrossBorderDecide)]
    public async Task<IResult> AskClarification([FromRoute] Guid id, [FromBody] CountryRequestTextInput input, [FromServices] SvcCrossBorder svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.AskClarificationAsync(id, input, user.Subject(), ct));
    }

    // O38: the requester answers the provider's question.
    [HttpPost("cross-border-requests/{id:guid}/clarify")]
    [RequiredPermission(Permissions.CrossBorderRequest)]
    public async Task<IResult> Clarify([FromRoute] Guid id, [FromBody] CountryRequestTextInput input, [FromServices] SvcCrossBorder svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.ClarifyAsync(id, input, user.Subject(), ct));
    }

    // O38: the requester withdraws a request that is not answered yet.
    [HttpPost("cross-border-requests/{id:guid}/withdraw")]
    [RequiredPermission(Permissions.CrossBorderRequest)]
    public async Task<IResult> Withdraw([FromRoute] Guid id, [FromBody] CountryRequestTextInput input, [FromServices] SvcCrossBorder svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.WithdrawAsync(id, input, user.Subject(), ct));
    }
}
