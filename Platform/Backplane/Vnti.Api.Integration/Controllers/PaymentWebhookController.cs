using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Core.Domain.Enums;
using Vnti.Infra.Services.Payments;

namespace Vnti.Api.Integration.Controllers;

[ApiController]
[VntiDeployment(VntiHost.Integration, StoreKind.Node)]
public sealed class PaymentWebhookController : ControllerBase
{
    // Payment provider webhook: authenticated by HMAC signature, not by a token.
    [HttpPost("/payments/v1/webhook")]
    [AllowAnonymous]
    [UnitOfWork]
    public async Task<IResult> ReceivePaymentEvent([FromServices] SvcPayments payments, CancellationToken ct)
    {
        var http = HttpContext;
        using var reader = new StreamReader(http.Request.Body);
        var body = await reader.ReadToEndAsync(ct);
        if (!payments.VerifySignature(http.Request.Headers[SvcPayments.SignatureHeader], body))
        {
            await AccessDenial.AuditAsync(http, "payment.webhook-rejected", "signature missing, wrong or outside tolerance");
            return Results.Unauthorized();
        }

        var webhook = JsonSerializer.Deserialize<PaymentWebhook>(body, Infra.Messaging.Outbox.JsonOptions);
        if (webhook is null)
        {
            return Results.BadRequest();
        }

        await payments.ApplyAsync(webhook, body, ct);
        return Results.Ok();
    }
}
