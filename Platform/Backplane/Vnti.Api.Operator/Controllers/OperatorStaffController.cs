using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Operator;
using Vnti.Core.Services.Security;
using Vnti.Infra.Services.Operator;

namespace Vnti.Api.Operator.Controllers;

public sealed record PrepareStatementRequest(string Country, string Currency);

public sealed record RecordTransferRequest(string Reference, DateOnly TransferredOn, decimal Amount);

public sealed record PublishContentRequest(string? ChangeNote);

public sealed record OperatorCountryView(string Code, string? Name, bool HasSecret);

/// <summary>ADR-073: the operator portal's API (operator staff tokens, permissions per action).</summary>
[Route("operator/v1/staff")]
[ApiController]
[UnitOfWork]
[VntiDeployment(VntiHost.Main, StoreKind.Operator)]
public sealed class OperatorStaffController : ControllerBase
{
    private string Actor => User.FindFirst("sub")?.Value ?? "unknown";

    [HttpGet("overview")]
    [RequiredPermission(Permissions.OperatorPaymentsRead)]
    public async Task<IResult> Overview([FromServices] SvcOperatorSettlement svc, CancellationToken ct) => Results.Ok(await svc.OverviewAsync(ct));

    [HttpGet("countries")]
    [RequiredPermission(Permissions.OperatorPaymentsRead)]
    public IResult Countries([FromServices] OperatorSettings settings) =>
        Results.Ok(settings.Countries.OrderBy(c => c.Key, StringComparer.Ordinal).Select(c => new OperatorCountryView(c.Key.ToUpperInvariant(), c.Value.Name, !string.IsNullOrEmpty(c.Value.Secret))).ToList());

    [HttpGet("payments")]
    [RequiredPermission(Permissions.OperatorPaymentsRead)]
    public async Task<IResult> Payments([FromQuery] string? country, [FromQuery] string? status, [FromQuery] DateTimeOffset? from, [FromQuery] DateTimeOffset? to,
        [FromServices] SvcOperatorPayments svc, CancellationToken ct, [FromQuery] int skip = 0, [FromQuery] int take = 50)
    {
        var (items, total) = await svc.ListAsync(country, status, from, to, Math.Max(skip, 0), Math.Clamp(take, 1, 200), ct);
        return Results.Ok(new { items, total });
    }

    [HttpGet("settlement/open")]
    [RequiredPermission(Permissions.OperatorPaymentsRead)]
    public async Task<IResult> Open([FromServices] SvcOperatorSettlement svc, CancellationToken ct) => Results.Ok(await svc.OpenAsync(ct));

    [HttpGet("settlement/statements")]
    [RequiredPermission(Permissions.OperatorPaymentsRead)]
    public async Task<IResult> Statements([FromQuery] string? country, [FromServices] SvcOperatorSettlement svc, CancellationToken ct) => Results.Ok(await svc.ListAsync(country, ct));

    [HttpGet("settlement/statements/{id:guid}")]
    [RequiredPermission(Permissions.OperatorPaymentsRead)]
    public async Task<IResult> Statement(Guid id, [FromServices] SvcOperatorSettlement svc, CancellationToken ct) => Results.Ok(await svc.GetAsync(id, ct));

    [HttpPost("settlement/statements")]
    [RequiredPermission(Permissions.OperatorSettlementManage)]
    public async Task<IResult> Prepare([FromBody] PrepareStatementRequest request, [FromServices] SvcOperatorSettlement svc, CancellationToken ct) =>
        Results.Ok(await svc.PrepareAsync(request.Country, request.Currency, Actor, ct));

    [HttpPost("settlement/statements/{id:guid}/transfer")]
    [RequiredPermission(Permissions.OperatorSettlementManage)]
    public async Task<IResult> Transfer(Guid id, [FromBody] RecordTransferRequest request, [FromServices] SvcOperatorSettlement svc, CancellationToken ct) =>
        Results.Ok(await svc.RecordTransferAsync(id, request.Reference, request.TransferredOn, request.Amount, Actor, ct));

    [HttpGet("content")]
    [RequiredPermission(Permissions.OperatorContentManage)]
    public async Task<IResult> Content([FromServices] SvcSharedContent svc, CancellationToken ct) => Results.Ok(await svc.StateAsync(ct));

    [HttpPut("content/draft")]
    [RequiredPermission(Permissions.OperatorContentManage)]
    public async Task<IResult> SaveDraft([FromBody] SharedContent content, [FromServices] SvcSharedContent svc, CancellationToken ct) => Results.Ok(await svc.SaveDraftAsync(content, Actor, ct));

    [HttpDelete("content/draft")]
    [RequiredPermission(Permissions.OperatorContentManage)]
    public async Task<IResult> DiscardDraft([FromServices] SvcSharedContent svc, CancellationToken ct)
    {
        await svc.DiscardDraftAsync(Actor, ct);
        return Results.NoContent();
    }

    [HttpPost("content/publish")]
    [RequiredPermission(Permissions.OperatorContentManage)]
    public async Task<IResult> Publish([FromBody] PublishContentRequest request, [FromServices] SvcSharedContent svc, CancellationToken ct) => Results.Ok(await svc.PublishAsync(request.ChangeNote, Actor, ct));
}

/// <summary>ADR-073: the published shared content, signed; every home service fetches it and checks the signature.</summary>
[Route("operator/v1/content")]
[ApiController]
[AllowAnonymous]
[VntiDeployment(VntiHost.Main, StoreKind.Operator)]
public sealed class SharedContentController : ControllerBase
{
    [HttpGet]
    public async Task<IResult> Get([FromServices] SvcSharedContent svc, CancellationToken ct) =>
        await svc.PublishedBundleAsync(ct) is { } bundle ? Results.Text(bundle, "application/jose") : Results.NoContent();

    [HttpGet("key")]
    public IResult Key([FromServices] OperatorContentKey key) => Results.Text(key.PublicPem(), "application/x-pem-file");
}
