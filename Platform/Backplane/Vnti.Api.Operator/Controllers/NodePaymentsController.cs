using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Operator;
using Vnti.Infra.Services.Operator;

namespace Vnti.Api.Operator.Controllers;

/// <summary>
/// ADR-073: what a node in operator collection mode calls. Each request names its country (X-Vnti-Country) and is
/// signed with that country's shared secret (X-Vnti-Signature over time, method, path and body); a node can reach only
/// its own payments.
/// </summary>
[Route("operator/v1")]
[ApiController]
[AllowAnonymous]
[UnitOfWork]
[VntiDeployment(VntiHost.Main, StoreKind.Operator)]
public sealed class NodePaymentsController(OperatorSettings settings, TimeProvider timeProvider) : ControllerBase
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [HttpPost("checkouts")]
    public async Task<IResult> Checkout([FromServices] SvcOperatorPayments svc, CancellationToken ct)
    {
        var (country, body) = await VerifiedAsync(ct);
        if (country is null)
        {
            return Results.Unauthorized();
        }

        var request = JsonSerializer.Deserialize<OperatorCheckoutRequest>(body, Json);
        return request is null ? Results.BadRequest() : Results.Ok(await svc.CheckoutAsync(country, request, ct));
    }

    [HttpPost("refunds")]
    public async Task<IResult> Refund([FromServices] SvcOperatorPayments svc, CancellationToken ct)
    {
        var (country, body) = await VerifiedAsync(ct);
        if (country is null)
        {
            return Results.Unauthorized();
        }

        var request = JsonSerializer.Deserialize<OperatorRefundRequest>(body, Json);
        return request is null ? Results.BadRequest() : Results.Ok(await svc.RefundAsync(country, request, ct));
    }

    [HttpGet("payments/records")]
    public async Task<IResult> Records([FromQuery] DateTimeOffset from, [FromQuery] DateTimeOffset to, [FromServices] SvcOperatorPayments svc, CancellationToken ct)
    {
        var (country, _) = await VerifiedAsync(ct);
        return country is null ? Results.Unauthorized() : Results.Ok(await svc.RecordsAsync(country, from, to, ct));
    }

    private async Task<(string? Country, string Body)> VerifiedAsync(CancellationToken ct)
    {
        using var reader = new StreamReader(Request.Body, Encoding.UTF8);
        var body = await reader.ReadToEndAsync(ct);
        var code = Request.Headers[OperatorWire.CountryHeader].ToString().Trim().ToUpperInvariant();
        var country = settings.Country(code);
        var pathAndQuery = Request.Path.Value + Request.QueryString.Value;
        if (country is null || !OperatorWire.Verify(Request.Headers[OperatorWire.SignatureHeader], country.Secret, timeProvider.GetUtcNow(), Request.Method, pathAndQuery, body))
        {
            await AccessDenial.AuditAsync(HttpContext, "operator.node-rejected", $"unsigned or wrongly signed call for country '{code}'");
            return (null, body);
        }

        return (code, body);
    }
}

/// <summary>ADR-073: the operator's payment provider posts its events here (signed with the operator merchant's secret).</summary>
[Route("operator/v1/provider")]
[ApiController]
[AllowAnonymous]
[UnitOfWork]
[VntiDeployment(VntiHost.Main, StoreKind.Operator)]
public sealed class ProviderWebhookController(OperatorSettings settings, TimeProvider timeProvider) : ControllerBase
{
    [HttpPost("webhook")]
    public async Task<IResult> Webhook([FromServices] SvcOperatorPayments svc, CancellationToken ct)
    {
        using var reader = new StreamReader(Request.Body, Encoding.UTF8);
        var body = await reader.ReadToEndAsync(ct);
        if (!OperatorWire.VerifyWebhook(Request.Headers[OperatorWire.SignatureHeader], settings.ProviderWebhookSecret, timeProvider.GetUtcNow(), body))
        {
            await AccessDenial.AuditAsync(HttpContext, "operator.webhook-rejected", "payment provider event with a wrong signature");
            return Results.Unauthorized();
        }

        await svc.ApplyProviderEventAsync(body, ct);
        return Results.Ok();
    }
}
