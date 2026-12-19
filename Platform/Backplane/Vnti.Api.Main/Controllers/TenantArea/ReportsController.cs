using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Security;
using Vnti.Di;
using Vnti.Infra.Services.Payments;
using Vnti.Infra.Services.Reporting;

namespace Vnti.Api.Main.Controllers.TenantArea;

[Route("api/countries/{countryCode}")]
[ApiController]
[CountryScoped]
[UnitOfWork]
[VntiDeployment(VntiHost.Main, StoreKind.Node)]
public sealed class ReportsController : ControllerBase
{
    // FR-PAY-008, 009: fee ledger by recipient and account code, and reconciliation with the payment provider.
    [HttpGet("reports/settlement")]
    [RequiredPermission(Permissions.ReportsRead)]
    public async Task<IResult> Build([FromQuery] string? from, [FromQuery] string? to, [FromServices] SvcSettlement svc, [FromServices] Vnti.Infra.Services.Settings.CountryDays days, CancellationToken ct)
    {
        // OP item 1: the country's local days, checked on the server.
        var range = await days.ParseAsync(from, to, ct);
        return Results.Ok(await svc.BuildAsync(range?.From, range?.To, ct));
    }

    // ADR-032 A5: the operator's share for a period, signed by this node, for the country to settle with the operator.
    [HttpGet("reports/settlement/platform-statement")]
    [RequiredPermission(Permissions.ReportsRead)]
    public async Task<IResult> BuildPlatformStatement([FromQuery] string? from, [FromQuery] string? to, [FromServices] SvcSettlement svc, [FromServices] FederationSigningKey key, [FromServices] Vnti.Contracts.Federation.MemberListPublisher publisher, [FromServices] TimeProvider time, [FromServices] Vnti.Infra.Services.Settings.CountryDays days, CancellationToken ct)
    {
        var range = await days.ParseAsync(from, to, ct);
        var statement = PlatformStatement.Of(await svc.BuildAsync(range?.From, range?.To, ct), publisher.DeploymentId);
        var signed = Vnti.Contracts.Federation.SignedDocument.Sign(
            Vnti.Contracts.Federation.SignedDocument.PlatformStatementType, publisher.DeploymentId, JsonSerializer.SerializeToElement(statement, PlatformStatement.Json), time.GetUtcNow(), null, key.Credentials);
        return Results.Ok(new { statement, signed });
    }

    [HttpGet("reports/operations")]
    [RequiredPermission(Permissions.ReportsRead)]
    public async Task<IResult> BuildOperations([FromQuery] string? from, [FromQuery] string? to, [FromServices] SvcNodeReports svc, [FromServices] Vnti.Infra.Services.Settings.CountryDays days, CancellationToken ct)
    {
        var range = await days.ParseAsync(from, to, ct);
        return Results.Ok(await svc.BuildAsync(range?.From, range?.To, ct));
    }
}
